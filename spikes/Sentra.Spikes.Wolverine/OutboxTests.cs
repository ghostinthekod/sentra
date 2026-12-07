using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using JasperFx;
using JasperFx.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Kafka;
using Wolverine.Postgresql;

namespace Sentra.Spikes.Wolverine;

/// <summary>
/// ADR 0002 assumes Wolverine can commit a row and its outgoing event in one PostgreSQL transaction through EF Core,
/// and relay the event to Kafka afterwards. These tests are the evidence.
/// </summary>
public sealed class OutboxTests(Containers containers) : IClassFixture<Containers>
{
    private const string Topic = "spike.events";
    private const string UnreachableBroker = "localhost:1";

    [Fact]
    public async Task A_saved_row_has_its_event_on_the_topic_as_plain_json_with_its_key()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateSpikeTableAsync(ct);
        using var host = await StartHostAsync(containers.KafkaBootstrapServers, ct);
        var rowId = Guid.NewGuid();

        await SaveRowAndPublishAsync(host, rowId, "tenant-a:user-1", ct);

        Assert.True(await RowExistsAsync(rowId, ct));
        var record = FindOnTopic(rowId, TimeSpan.FromSeconds(30));
        Assert.NotNull(record);
        Assert.Equal("tenant-a:user-1", record.Message.Key);
        Assert.Equal(new SpikeEvent(rowId), JsonSerializer.Deserialize<SpikeEvent>(record.Message.Value, JsonSerializerOptions.Web));
        Assert.Equal(typeof(SpikeEvent).FullName, HeaderOf(record, "message-type"));
    }

    [Fact]
    public async Task A_message_with_a_declared_identity_carries_it_as_its_message_type()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateSpikeTableAsync(ct);
        using var host = await StartHostAsync(containers.KafkaBootstrapServers, ct);
        var rowId = Guid.NewGuid();

        await SaveRowAndPublishAsync(host, rowId, "tenant-a:user-1", ct, new SpikeNamedEvent(rowId));

        var record = FindOnTopic(rowId, TimeSpan.FromSeconds(30));
        Assert.NotNull(record);
        Assert.Equal("sentra.spike-named", HeaderOf(record, "message-type"));
    }

    [Fact]
    public async Task When_the_event_cannot_be_stored_the_row_is_not_saved()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateSpikeTableAsync(ct);
        using var host = await StartHostAsync(containers.KafkaBootstrapServers, ct);
        var rowId = Guid.NewGuid();
        await ExecuteAsync("alter table wolverine.wolverine_outgoing_envelopes rename to parked_envelopes", ct);
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => SaveRowAndPublishAsync(host, rowId, "tenant-a:user-1", ct));
        }
        finally
        {
            await ExecuteAsync("alter table wolverine.parked_envelopes rename to wolverine_outgoing_envelopes", ct);
        }

        Assert.False(await RowExistsAsync(rowId, ct));
    }

    [Fact]
    public async Task When_the_row_cannot_be_saved_no_event_is_published()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateSpikeTableAsync(ct);
        using var host = await StartHostAsync(containers.KafkaBootstrapServers, ct);
        var rowId = Guid.NewGuid();
        await SaveRowAndPublishAsync(host, rowId, "tenant-a:user-1", ct);
        Assert.NotNull(FindOnTopic(rowId, TimeSpan.FromSeconds(30)));

        // The same primary key again: the insert fails, so the whole transaction must roll back.
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveRowAndPublishAsync(host, rowId, "tenant-a:user-2", ct));

        Assert.Null(FindOnTopic(rowId, TimeSpan.FromSeconds(10), key: "tenant-a:user-2"));
    }

    [Fact]
    public async Task An_event_committed_while_kafka_is_unreachable_is_relayed_by_the_next_process()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateSpikeTableAsync(ct);
        var rowId = Guid.NewGuid();
        using (var setUp = await StartHostAsync(containers.KafkaBootstrapServers, ct))
        {
            // Creates Wolverine's tables and the topic, as an earlier healthy run of the service would have.
            await setUp.StopAsync(ct);
        }

        using (var cutOff = await StartHostAsync(UnreachableBroker, ct))
        {
            await SaveRowAndPublishAsync(cutOff, rowId, "tenant-a:user-1", ct);
            Assert.True(await RowExistsAsync(rowId, ct));
            await cutOff.StopAsync(ct);
        }

        Assert.Equal(1, await CountAsync("select count(*) from wolverine.wolverine_outgoing_envelopes", ct));

        using var next = await StartHostAsync(containers.KafkaBootstrapServers, ct);

        Assert.NotNull(FindOnTopic(rowId, TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public async Task Without_the_durable_outbox_an_event_committed_while_kafka_is_unreachable_is_lost()
    {
        var ct = TestContext.Current.CancellationToken;
        await CreateSpikeTableAsync(ct);
        var rowId = Guid.NewGuid();
        using (var setUp = await StartHostAsync(containers.KafkaBootstrapServers, ct))
        {
            await setUp.StopAsync(ct);
        }

        using (var cutOff = await StartHostAsync(UnreachableBroker, ct, durable: false))
        {
            await SaveRowAndPublishAsync(cutOff, rowId, "tenant-a:user-1", ct);
            Assert.True(await RowExistsAsync(rowId, ct));
            await cutOff.StopAsync(ct);
        }

        using var next = await StartHostAsync(containers.KafkaBootstrapServers, ct, durable: false);

        Assert.Null(FindOnTopic(rowId, TimeSpan.FromSeconds(45)));
    }

    private async Task<IHost> StartHostAsync(string kafkaBootstrapServers, CancellationToken ct, bool durable = true)
    {
        var reachable = kafkaBootstrapServers != UnreachableBroker;
        return await Host.CreateDefaultBuilder()
            .UseWolverine(opts =>
            {
                opts.Services.AddDbContextWithWolverineIntegration<SpikeDbContext>(
                    db => db.UseNpgsql(containers.PostgresConnectionString));
                opts.PersistMessagesWithPostgresql(containers.PostgresConnectionString, "wolverine");
                opts.UseEntityFrameworkCoreTransactions();

                var kafka = opts.UseKafka(kafkaBootstrapServers);
                var topic = opts.PublishAllMessages().ToKafkaTopic(Topic);
                if (durable)
                {
                    topic.UseDurableOutbox();
                }

                // Setting up resources at startup creates the topics, which fails the start when Kafka is unreachable.
                if (reachable)
                {
                    kafka.AutoProvision();
                    opts.Services.AddResourceSetupOnStartup();
                }
            })
            .StartAsync(ct);
    }

    private static async Task SaveRowAndPublishAsync(
        IHost host, Guid rowId, string key, CancellationToken ct, object? message = null)
    {
        using var scope = host.Services.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IDbContextOutbox<SpikeDbContext>>();
        outbox.DbContext.Rows.Add(new SpikeRow { Id = rowId });
        await outbox.PublishAsync(message ?? new SpikeEvent(rowId), new DeliveryOptions { PartitionKey = key });
        await outbox.SaveChangesAndFlushMessagesAsync(ct);
    }

    private Task CreateSpikeTableAsync(CancellationToken ct) =>
        ExecuteAsync("create table if not exists spike_rows (id uuid primary key)", ct);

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

    private static string? HeaderOf(ConsumeResult<string, string> record, string name) =>
        record.Message.Headers.TryGetLastBytes(name, out var bytes) ? Encoding.UTF8.GetString(bytes) : null;

    private async Task<bool> RowExistsAsync(Guid rowId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(containers.PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select count(*) from spike_rows where id = @id", connection);
        command.Parameters.AddWithValue("id", rowId);
        return (long)(await command.ExecuteScalarAsync(ct))! == 1;
    }

    // Reads the topic from the start with a plain Kafka client, the way a consumer outside Wolverine would.
    private ConsumeResult<string, string>? FindOnTopic(Guid rowId, TimeSpan timeout, string? key = null)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = containers.KafkaBootstrapServers,
            GroupId = $"spike-reader-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
        };
        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(Topic);
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            ConsumeResult<string, string>? record;
            try
            {
                record = consumer.Consume(TimeSpan.FromSeconds(1));
            }
            catch (ConsumeException)
            {
                // The topic does not exist yet.
                continue;
            }

            if (record?.Message.Value.Contains(rowId.ToString(), StringComparison.Ordinal) == true
                && (key is null || record.Message.Key == key))
            {
                return record;
            }
        }

        return null;
    }
}
