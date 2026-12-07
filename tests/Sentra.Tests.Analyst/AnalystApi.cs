using System.Net.Http.Json;
using Confluent.Kafka;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Sentra.Contracts;
using Sentra.Tests.Shared;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Wolverine;
using Wolverine.Kafka;

namespace Sentra.Tests.Analyst;

/// <summary>
/// The Analyst API running in-process against PostgreSQL and Kafka in containers, and a second small host
/// that stands in for the Pipeline Worker by publishing to <see cref="Topics.Incidents"/> the same way.
/// </summary>
public sealed class AnalystApi : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();
    private WebApplicationFactory<Program>? _factory;
    private static readonly TimeSpan TimeForALateDuplicate = TimeSpan.FromSeconds(3);
    private readonly BlindSpots _blindSpots = new();
    private readonly ClosedEscalations _closed = new();
    private readonly Rivals _rivals = new();
    private readonly DecidedApprovals _decided = new();
    private IHost? _pipeline;

    public HttpClient Client { get; private set; } = null!;

    /// <summary>A client that sends no token, as the cluster's probes do.</summary>
    public HttpClient AnonymousClient() => _factory!.CreateClient();

    /// <summary>The database the API uses, for tests that write another module's read model as its own host would.</summary>
    public string DatabaseConnectionString => _postgres.GetConnectionString();

    /// <summary>The inbox status of the message being handled, right after each commit of the API.</summary>
    internal InboxAtCommit InboxAtCommit { get; private set; } = null!;

    /// <summary>The decisions of analysts that reached the topic, as the Response Worker would receive them.</summary>
    public DecidedApprovals Decided => _decided;

    /// <summary>Announcements the API cannot handle until the test fixes the cause.</summary>
    public Faults Faults { get; } = new();

    /// <summary>Tenants whose browsers cannot be told of a change until the end of the run.</summary>
    public UnreachableListeners Unreachable { get; } = new();

    /// <summary>The API's own services, for tests that stand in for two requests at the same moment.</summary>
    public IServiceProvider Services => _factory!.Services;

    /// <summary>A handler that reaches the API in-process without a token, for a client that is not <see cref="Client"/>, such as SignalR's.</summary>
    public HttpMessageHandler CreateHandler() => _factory!.Server.CreateHandler();

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await Task.WhenAll(_postgres.StartAsync(ct), _kafka.StartAsync(ct));
        InboxAtCommit = new InboxAtCommit(_postgres.GetConnectionString(), "wolverine_analyst");
        _pipeline = await Host.CreateDefaultBuilder()
            .ConfigureServices(services => services.AddSingleton(_closed).AddSingleton(_decided))
            .UseWolverine(options =>
            {
                options.Discovery.DisableConventionalDiscovery().IncludeType<EscalationClosedHandler>().IncludeType<ApprovalDecidedHandler>();
                options.UseKafka(_kafka.GetBootstrapAddress())
                    .ConfigureConsumers(consumer =>
                    {
                        consumer.GroupId = "sentra-tests";
                        consumer.AutoOffsetReset = AutoOffsetReset.Earliest;
                    })
                    .AutoProvision();

                // As another module hears what the Analyst API publishes.
                options.ListenToKafkaTopic(Topics.Incidents);
                options.ListenToKafkaTopic(Topics.Responses);

                // As the Response Worker creates the topic and announces a held action on it.
                options.PublishMessage<ResponseActionHeld>().ToKafkaTopic(Topics.Responses).Specification(topic => topic.NumPartitions = 12);
                options.PublishMessage<ResponseActionExpired>().ToKafkaTopic(Topics.Responses).Specification(topic => topic.NumPartitions = 12);

                // As the Pipeline Worker creates the topic and publishes to it.
                options.PublishMessage<IncidentEscalated>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
                options.PublishMessage<IncidentTriaged>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
                options.PublishMessage<IncidentOpened>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
                options.PublishMessage<AlertJoinedIncident>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
                options.PublishMessage<IncidentAutoResolved>().ToKafkaTopic(Topics.Incidents).Specification(topic => topic.NumPartitions = 12);
            })
            .StartAsync(ct);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:sentra", _postgres.GetConnectionString());
            host.UseSetting("ConnectionStrings:kafka", _kafka.GetBootstrapAddress());
            foreach (var (key, value) in TestTokens.Settings)
            {
                host.UseSetting(key, value);
            }

            host.ConfigureTestServices(services =>
            {
                services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, TestTokens.Trust);
                services.StageTheRepository(_blindSpots, _rivals, Faults);
                services.StageTheListeners(Unreachable);
                services.WatchTheInboxAtCommit(InboxAtCommit);
            });
        });
        Client = _factory.CreateDefaultClient(new TenantOfTheRouteTokens());
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_pipeline is not null)
        {
            await _pipeline.StopAsync(CancellationToken.None);
            _pipeline.Dispose();
        }

        await _postgres.DisposeAsync();
        await _kafka.DisposeAsync();
    }

    /// <summary>Publishes a message about an incident as the Pipeline Worker does, keyed by tenant and entity.</summary>
    public async Task PublishAsync(object message, TenantId tenantId, string entityKind, string entityId, CancellationToken ct)
    {
        // Wolverine's publish takes no token, so cancellation is honoured before the call.
        ct.ThrowIfCancellationRequested();
        var bus = _pipeline!.Services.GetRequiredService<IMessageBus>();
        await bus.PublishAsync(message, new DeliveryOptions { PartitionKey = EntityPartitionKey.For(tenantId, entityKind, entityId) });
    }

    /// <summary>Asks the API for the tenant's open escalations until there are this many, and returns them as listed.</summary>
    public async Task<IReadOnlyList<ListedEscalation>> OpenEscalationsOnceAsync(string tenantId, int expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var listed = await OpenEscalationsAsync(tenantId, ct);
            if (listed.Count == expected)
            {
                return listed;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"{tenantId} did not have {expected} open escalation(s) after a minute.");
    }

    public async Task<IReadOnlyList<ListedEscalation>> OpenEscalationsAsync(string tenantId, CancellationToken ct) =>
        (await Client.GetFromJsonAsync<List<ListedEscalation>>($"/tenants/{tenantId}/escalations", ct))!;

    public Task<HttpResponseMessage> ClaimAsync(string tenantId, Guid escalationId, string analyst, CancellationToken ct) =>
        PostAsAsync(analyst, tenantId, $"/tenants/{tenantId}/escalations/{escalationId}/claim", new { }, ct);

    public Task<HttpResponseMessage> CloseAsync(string tenantId, Guid escalationId, string analyst, string outcome, CancellationToken ct) =>
        PostAsAsync(analyst, tenantId, $"/tenants/{tenantId}/escalations/{escalationId}/close", new { outcome }, ct);

    /// <summary>Posts as this analyst, signed in with the role of the tenant, as the web app does for whoever signed in.</summary>
    public async Task<HttpResponseMessage> PostAsAsync(string analyst, string tenantId, string path, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new("Bearer", TestTokens.ForAnalyst(analyst, Uri.UnescapeDataString(tenantId)));
        return await Client.SendAsync(request, ct);
    }

    /// <summary>Publishes that an incident about this user was escalated, waits until the API lists it, and returns it as listed.</summary>
    public Task<ListedEscalation> AnOpenEscalationAsync(string tenantId, string userId, CancellationToken ct) =>
        AnOpenEscalationAsync(tenantId, "user", userId, ct);

    public async Task<ListedEscalation> AnOpenEscalationAsync(string tenantId, string entityKind, string entityId, CancellationToken ct)
    {
        var escalated = new IncidentEscalated(
            new TenantId(tenantId), Guid.CreateVersion7(), entityKind, entityId, 0.6, ["No earlier sign-in from Nigeria"], DateTimeOffset.UtcNow);
        await PublishAsync(escalated, escalated.TenantId, escalated.EntityKind, escalated.EntityId, ct);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var listed = (await OpenEscalationsAsync(tenantId, ct)).SingleOrDefault(escalation => escalation.IncidentId == escalated.IncidentId);
            if (listed is not null)
            {
                return listed;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"The escalation of {entityId} was not listed after a minute.");
    }

    /// <summary>
    /// Every message that this escalation was closed, as another module would receive them. Waits for the first,
    /// then long enough for a second one, which there must never be, to show up.
    /// </summary>
    public async Task<IReadOnlyList<EscalationClosed>> ClosedMessagesAsync(Guid escalationId, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (_closed.Of(escalationId).Count == 0)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"No message that escalation {escalationId} was closed after a minute.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        await Task.Delay(TimeForALateDuplicate, ct);
        return _closed.Of(escalationId);
    }

    public async Task<IReadOnlyList<ListedDeadLetter>> DeadLettersAsync(CancellationToken ct) =>
        (await Client.GetFromJsonAsync<List<ListedDeadLetter>>("/dead-letters", ct))!;

    /// <summary>Asks for the dead letters until one has this text in its reason, and returns it.</summary>
    public async Task<ListedDeadLetter> DeadLetterAboutAsync(string text, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var found = (await DeadLettersAsync(ct)).FirstOrDefault(letter => letter.Reason.Contains(text, StringComparison.Ordinal));
            if (found is not null)
            {
                return found;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }

        throw new TimeoutException($"No dead letter about {text} after a minute.");
    }

    public Task<HttpResponseMessage> ReplayAsync(Guid deadLetterId, CancellationToken ct) =>
        Client.PostAsync(new Uri($"/dead-letters/{deadLetterId}/replay", UriKind.Relative), null, ct);

    /// <summary>Runs the move right after the API's next request has read this escalation or held action, before that request saves.</summary>
    public void AfterTheNextReadOf(Guid id, Func<Task> rivalMove) => _rivals.After(id, rivalMove);

    /// <summary>
    /// Makes the API's next check for an escalation of this incident, or for a held action with this id, answer "none",
    /// as it would a moment before another replica stores one.
    /// </summary>
    public void MissTheNextCheckFor(Guid id) => _blindSpots.Add(id);

    /// <summary>
    /// Expires the held action in the store without the API, as an expiry handled at the same moment would:
    /// the expiry is recorded and the version moves on.
    /// </summary>
    public async Task ExpireBehindTheApisBackAsync(Guid actionId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "update analyst.held_response_actions set expired_at = now(), version = version + 1 where id = @id", connection);
        command.Parameters.AddWithValue("id", actionId);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Waits until this many messages naming the tenant are set aside.</summary>
    public async Task DeadLettersOnceAsync(string tenantId, long expected, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (await CountDeadLettersAsync(tenantId, ct) != expected)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"{tenantId} did not have {expected} dead letter(s) after a minute.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }

    /// <summary>How many messages naming this tenant the API gave up on and set aside.</summary>
    public async Task<long> CountDeadLettersAsync(string tenantId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "select count(*) from wolverine_analyst.wolverine_dead_letters where position(convert_to(@tenant, 'UTF8') in body) > 0", connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }
}

/// <summary>A dead letter as the API lists it.</summary>
public sealed record ListedDeadLetter(Guid Id, string MessageType, string ExceptionType, string Reason, DateTimeOffset SentAt);

/// <summary>An escalation as the API lists it.</summary>
public sealed record ListedEscalation(
    Guid Id, Guid IncidentId, string EntityKind, string EntityId, double Confidence, IReadOnlyList<string> Reasons, DateTimeOffset EscalatedAt,
    string? ClaimedBy = null);

[CollectionDefinition(Name)]
public sealed class AnalystApiTests : ICollectionFixture<AnalystApi>
{
    public const string Name = "Analyst API";
}
