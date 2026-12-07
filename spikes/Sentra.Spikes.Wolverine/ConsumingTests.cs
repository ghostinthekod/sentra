using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using JasperFx.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using Wolverine.Kafka;
using Wolverine.Persistence.Durability;
using Wolverine.Persistence.Durability.DeadLetterManagement;
using Wolverine.Postgresql;

namespace Sentra.Spikes.Wolverine;

/// <summary>
/// ADR 0001 and 0002 assume a Wolverine handler consuming from Kafka handles a redelivered message once,
/// retries a failing one, sets aside one that keeps failing, and shares a topic with other consumers in its group.
/// ADR 0005 assumes a scheduled message survives a restart; ADR 0008 that a trace continues across Kafka.
/// </summary>
public sealed class ConsumingTests(Containers containers) : IClassFixture<Containers>
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    // Long enough for a second, unwanted delivery to show up.
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task A_record_redelivered_to_the_next_process_is_handled_once()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateHandledTableAsync(ct);
        const string topic = "spike.inbox.duplicate";
        var message = new InboxMessage(Guid.NewGuid(), "tenant-a:user-1", 1, "ok");
        var marker = new InboxMessage(Guid.NewGuid(), "tenant-a:user-1", 2, "ok");
        var envelopeId = Guid.NewGuid();
        using (var first = await StartHostAsync(topic, "node-1", ct))
        {
            await ProduceRawAsync(topic, envelopeId, message, ct);
            await WaitForAsync("message handled", () => HandledCountAsync(message.Id, ct), 1, ct);
            await first.StopAsync(ct);
        }

        // The same record again, as Kafka redelivers it when the offset was not committed before a crash.
        await ProduceRawAsync(topic, envelopeId, message, ct);
        await ProduceRawAsync(topic, Guid.NewGuid(), marker, ct);
        using var second = await StartHostAsync(topic, "node-2", ct);

        // The marker was produced last, so once it is handled the duplicate has been seen.
        await WaitForAsync("marker handled", () => HandledCountAsync(marker.Id, ct), 1, ct);
        Assert.Equal(1, await HandledCountAsync(message.Id, ct));
        Assert.Equal(1, InboxMessageHandler.Attempts[message.Id]);
    }

    [Fact]
    public async Task A_failing_handler_is_retried_until_it_succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateHandledTableAsync(ct);
        using var host = await StartHostAsync("spike.inbox.retry", "node-1", ct);
        var message = new InboxMessage(Guid.NewGuid(), "tenant-a:user-1", 1, InboxMessageHandler.FailTwice);

        await PublishAsync(host, message, ct);

        await WaitForAsync("message handled", () => HandledCountAsync(message.Id, ct), 1, ct);
        Assert.Equal(3, InboxMessageHandler.Attempts[message.Id]);
    }

    [Fact]
    public async Task A_message_that_keeps_failing_is_dead_lettered_the_next_one_is_handled_and_a_replay_works()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateHandledTableAsync(ct);
        InboxMessageHandler.PoisonIsCured = false;
        using var host = await StartHostAsync("spike.inbox.poison", "node-1", ct);
        var poison = new InboxMessage(Guid.NewGuid(), "tenant-a:user-1", 1, InboxMessageHandler.Poison);
        var next = new InboxMessage(Guid.NewGuid(), "tenant-a:user-1", 2, "ok");

        await PublishAsync(host, poison, ct);
        await PublishAsync(host, next, ct);

        await WaitForAsync("next message handled", () => HandledCountAsync(next.Id, ct), 1, ct);
        await WaitForAsync("dead letters", () => CountAsync("select count(*) from wolverine.wolverine_dead_letters", ct), 1, ct);
        Assert.Equal(0, await HandledCountAsync(poison.Id, ct));
        Assert.Equal(4, InboxMessageHandler.Attempts[poison.Id]);

        InboxMessageHandler.PoisonIsCured = true;
        var deadLetters = host.Services.GetRequiredService<IMessageStore>().DeadLetters;
        await deadLetters.ReplayAsync(new DeadLetterEnvelopeQuery(), ct);

        await WaitForAsync("replayed message handled", () => HandledCountAsync(poison.Id, ct), 1, ct);
        Assert.Equal(5, InboxMessageHandler.Attempts[poison.Id]);
        Assert.Equal(0, await CountAsync("select count(*) from wolverine.wolverine_dead_letters", ct));
    }

    [Fact]
    public async Task Two_consumers_in_one_group_share_the_topic_and_keep_the_order_per_key()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateHandledTableAsync(ct);
        const string topic = "spike.inbox.shared";
        using var first = await StartHostAsync(topic, "node-1", ct, DurabilityMode.Balanced);
        using var second = await StartHostAsync(topic, "node-2", ct, DurabilityMode.Balanced);

        // Gives the group time to rebalance, so both consumers hold partitions before the messages arrive.
        await Task.Delay(TimeSpan.FromSeconds(15), ct);
        string[] keys = ["tenant-a:user-1", "tenant-a:user-2", "tenant-a:device-1", "tenant-b:user-1", "tenant-b:user-2", "tenant-b:device-1"];
        var messages = Enumerable.Range(1, 20)
            .SelectMany(sequence => keys.Select(key => new InboxMessage(Guid.NewGuid(), key, sequence, "ok")))
            .ToList();

        foreach (var message in messages)
        {
            await PublishAsync(first, message, ct);
        }

        var ids = messages.Select(message => message.Id).ToArray();
        await WaitForAsync("all messages handled", () => HandledCountAsync(ids, ct), messages.Count, ct);
        await Task.Delay(SettleTime, ct);
        var handled = await ReadHandledAsync(ids, ct);
        Assert.Equal(messages.Count, handled.Count);
        Assert.Equal(messages.Count, handled.Select(row => row.MessageId).Distinct().Count());
        Assert.Equal(["node-1", "node-2"], handled.Select(row => row.Node).Distinct().Order());
        Assert.All(handled.GroupBy(row => row.Key), perKey =>
        {
            Assert.Single(perKey.Select(row => row.Node).Distinct());
            Assert.Equal(Enumerable.Range(1, 20), perKey.OrderBy(row => row.Position).Select(row => row.Sequence));
        });
    }

    [Fact]
    public async Task A_scheduled_message_is_delivered_once_by_the_next_process_when_it_is_due()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateHandledTableAsync(ct);
        var ping = new ScheduledPing(Guid.NewGuid());
        var delay = TimeSpan.FromSeconds(20);
        var scheduledAt = Stopwatch.StartNew();
        await ScheduleInAHostThatStopsAsync(ping, delay, durableLocalQueues: true, ct);

        using var second = await StartHostAsync("spike.scheduled", "node-2", ct);

        await WaitForAsync("scheduled message handled", () => HandledCountAsync(ping.Id, ct), 1, ct);
        Assert.True(scheduledAt.Elapsed >= delay - TimeSpan.FromSeconds(1), $"Delivered early, after {scheduledAt.Elapsed}.");
        await Task.Delay(SettleTime, ct);
        var handled = await ReadHandledAsync([ping.Id], ct);
        Assert.Equal("node-2", Assert.Single(handled).Node);
    }

    [Fact]
    public async Task Without_durable_local_queues_a_scheduled_message_is_lost_when_its_host_stops()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateHandledTableAsync(ct);
        var ping = new ScheduledPing(Guid.NewGuid());
        var delay = TimeSpan.FromSeconds(10);
        await ScheduleInAHostThatStopsAsync(ping, delay, durableLocalQueues: false, ct);

        using var second = await StartHostAsync("spike.scheduled", "node-2", ct, durableLocalQueues: false);

        await Task.Delay(delay + TimeSpan.FromSeconds(20), ct);
        Assert.Equal(0, await HandledCountAsync(ping.Id, ct));
    }

    private async Task ScheduleInAHostThatStopsAsync(ScheduledPing ping, TimeSpan delay, bool durableLocalQueues, CancellationToken ct)
    {
        using var first = await StartHostAsync("spike.scheduled", "node-1", ct, durableLocalQueues: durableLocalQueues);
        using var scope = first.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMessageBus>().ScheduleAsync(ping, delay);
        await first.StopAsync(ct);
    }

    [Fact]
    public async Task The_consumer_continues_the_trace_of_the_publisher()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateHandledTableAsync(ct);
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        using var source = new ActivitySource("Sentra.Spikes");
        using var host = await StartHostAsync("spike.trace", "node-1", ct);
        var message = new InboxMessage(Guid.NewGuid(), "tenant-a:user-1", 1, "ok");

        string publisherTraceId;
        using (var publishing = source.StartActivity("publish"))
        {
            publisherTraceId = publishing!.TraceId.ToString();
            await PublishAsync(host, message, ct);
        }

        await WaitForAsync("message handled", () => HandledCountAsync(message.Id, ct), 1, ct);
        Assert.Equal(publisherTraceId, InboxMessageHandler.TraceIds[message.Id]);
    }

    private async Task<IHost> StartHostAsync(
        string topic, string node, CancellationToken ct, DurabilityMode mode = DurabilityMode.Solo, bool durableLocalQueues = true)
    {
        return await Host.CreateDefaultBuilder()
            .UseWolverine(opts =>
            {
                opts.ApplicationAssembly = typeof(ConsumingTests).Assembly;
                opts.Durability.Mode = mode;

                // Without this a message scheduled for later lives only in memory and is lost on a restart.
                if (durableLocalQueues)
                {
                    opts.Policies.UseDurableLocalQueues();
                }
                opts.Services.AddSingleton(new NodeName(node));
                opts.Services.AddDbContextWithWolverineIntegration<SpikeDbContext>(
                    db => db.UseNpgsql(containers.PostgresConnectionString));
                opts.PersistMessagesWithPostgresql(containers.PostgresConnectionString, "wolverine");
                opts.UseEntityFrameworkCoreTransactions();
                opts.Policies.AutoApplyTransactions();
                opts.Policies.OnException<InvalidOperationException>()
                    .RetryWithCooldown(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200));

                opts.UseKafka(containers.KafkaBootstrapServers)
                    .ConfigureConsumers(consumer =>
                    {
                        consumer.GroupId = $"group-{topic}";
                        consumer.AutoOffsetReset = AutoOffsetReset.Earliest;
                    })
                    .AutoProvision();
                opts.PublishMessage<InboxMessage>().ToKafkaTopic(topic)
                    .Specification(spec => spec.NumPartitions = 4)
                    .UseDurableOutbox();
                opts.ListenToKafkaTopic(topic).UseDurableInbox().Sequential();
                opts.Services.AddResourceSetupOnStartup();
            })
            .StartAsync(ct);
    }

    private static async Task PublishAsync(IHost host, InboxMessage message, CancellationToken ct)
    {
        using var scope = host.Services.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IDbContextOutbox<SpikeDbContext>>();
        await outbox.PublishAsync(message, new DeliveryOptions { PartitionKey = message.Key });
        await outbox.SaveChangesAndFlushMessagesAsync(ct);
    }

    // Writes a record the way another producer, or a redelivery, would: same envelope id, same payload.
    private async Task ProduceRawAsync(string topic, Guid envelopeId, InboxMessage message, CancellationToken ct)
    {
        using var producer = new ProducerBuilder<string, string>(
            new ProducerConfig { BootstrapServers = containers.KafkaBootstrapServers }).Build();
        var headers = new Headers
        {
            { "id", Encoding.UTF8.GetBytes(envelopeId.ToString()) },
            { "message-type", Encoding.UTF8.GetBytes(typeof(InboxMessage).FullName!) },
            { "content-type", Encoding.UTF8.GetBytes("application/json") },
        };
        var value = $$"""{"id":"{{message.Id}}","key":"{{message.Key}}","sequence":{{message.Sequence}},"behaviour":"{{message.Behaviour}}"}""";
        await producer.ProduceAsync(topic, new Message<string, string> { Key = message.Key, Value = value, Headers = headers }, ct);
    }

    private static async Task WaitForAsync(string what, Func<Task<long>> read, long expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + Patience;
        long actual;
        while ((actual = await read()) != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(250, ct);
        }

        Assert.True(expected == actual, $"{what}: expected {expected} but was {actual} after {Patience.TotalSeconds} s.");
    }

    private Task<long> HandledCountAsync(Guid messageId, CancellationToken ct) => HandledCountAsync([messageId], ct);

    private async Task<long> HandledCountAsync(Guid[] messageIds, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(containers.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select count(*) from spike_handled where message_id = any(@ids)", connection);
        command.Parameters.AddWithValue("ids", messageIds);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private async Task<List<HandledRow>> ReadHandledAsync(Guid[] messageIds, CancellationToken ct)
    {
        var options = new DbContextOptionsBuilder<SpikeDbContext>().UseNpgsql(containers.PostgresConnectionString).Options;
        await using var db = new SpikeDbContext(options);
        return await db.Handled.AsNoTracking().Where(row => messageIds.Contains(row.MessageId)).ToListAsync(ct);
    }

    private Task CreateHandledTableAsync(CancellationToken ct) => ExecuteAsync(
        "create table if not exists spike_handled (position bigserial primary key, message_id uuid, node text, key text, sequence int)", ct);

    private async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(containers.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<long> CountAsync(string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(containers.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }
}
