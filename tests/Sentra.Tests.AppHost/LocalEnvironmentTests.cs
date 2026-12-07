using System.Net;
using System.Net.Http.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Npgsql;

namespace Sentra.Tests.AppHost;

/// <summary>
/// Needs a running container runtime. Runs the host through Aspire's testing builder, so it does not cover
/// what only `dotnet run` does at start-up: the development certificate and the dashboard.
/// </summary>
public sealed class LocalEnvironmentTests
{
    // Generous, because the first run on a machine pulls the container images.
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task Host_brings_up_the_sentra_database_and_kafka()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        Assert.Contains(builder.Resources, resource => resource.Name == "sentra");
        Assert.Contains(builder.Resources, resource => resource.Name == "kafka");

        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);

        await app.ResourceNotifications.WaitForResourceHealthyAsync("sentra", timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("kafka", timeout.Token);
    }

    [Fact]
    public async Task Host_runs_the_ingestion_api_wired_to_the_database_and_kafka()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        Assert.Contains(builder.Resources, resource => resource.Name == "ingestion");

        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("ingestion", timeout.Token);

        using var client = app.CreateHttpClient("ingestion");
        var alert = new
        {
            sourceAlertId = Guid.NewGuid().ToString(),
            entity = new { kind = "device", id = "laptop-17" },
            title = "Malware detected",
            severity = "critical",
            occurredAt = DateTimeOffset.UtcNow,
        };
        using var response = await client.PostAsJsonAsync("/tenants/tenant-a/alerts", alert, timeout.Token);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task An_alert_posted_to_the_ingestion_api_becomes_an_incident_in_the_pipeline_worker()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        Assert.Contains(builder.Resources, resource => resource.Name == "pipeline");

        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("ingestion", timeout.Token);
        await app.ResourceNotifications.WaitForResourceAsync("pipeline", KnownResourceStates.Running, timeout.Token);

        var sourceAlertId = Guid.NewGuid().ToString();
        using var client = app.CreateHttpClient("ingestion");
        var alert = new
        {
            sourceAlertId,
            entity = new { kind = "user", id = $"{sourceAlertId}@contoso.example" },
            title = "Sign-in from an unfamiliar country",
            severity = "high",
            occurredAt = DateTimeOffset.UtcNow,
        };
        using var response = await client.PostAsJsonAsync("/tenants/tenant-a/alerts", alert, timeout.Token);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var database = await app.GetConnectionStringAsync("sentra", timeout.Token);
        Assert.Equal(1, await IncidentsAboutAsync(database!, $"{sourceAlertId}@contoso.example", timeout.Token));

        // The rules name the most severe alert as their reason; a model would not. So this test reached no model.
        var reason = await FirstReasonOfTheVerdictAsync(database!, $"{sourceAlertId}@contoso.example", timeout.Token);
        Assert.StartsWith("Most severe alert is high", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_runs_the_response_worker_and_it_prepares_its_schema()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        Assert.Contains(builder.Resources, resource => resource.Name == "response");

        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceAsync("response", KnownResourceStates.Running, timeout.Token);

        var database = await app.GetConnectionStringAsync("sentra", timeout.Token);
        Assert.True(await TableExistsOnceAsync(database!, "response.response_actions", timeout.Token));
    }

    // Polls, because the worker migrates its schema after it is reported as running.
    private static async Task<bool> TableExistsOnceAsync(string database, string table, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select to_regclass(@table) is not null", connection);
        command.Parameters.AddWithValue("table", table);
        var exists = false;
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(1);
        while (!exists && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            exists = (bool)(await command.ExecuteScalarAsync(ct))!;
        }

        return exists;
    }

    [Fact]
    public async Task Host_runs_the_analyst_api_wired_to_the_database_and_kafka()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        Assert.Contains(builder.Resources, resource => resource.Name == "analyst");

        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("analyst", timeout.Token);

        using var client = app.CreateHttpClient("analyst");
        using var response = await client.GetAsync(new Uri("/tenants/tenant-a/escalations", UriKind.Relative), timeout.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_held_action_an_analyst_approves_in_the_analyst_api_is_executed_by_the_response_worker()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("ingestion", timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("analyst", timeout.Token);
        await app.ResourceNotifications.WaitForResourceAsync("response", KnownResourceStates.Running, timeout.Token);

        // The rules call a high alert malicious, and a tenant without a guardrail policy has its action held.
        var device = $"laptop-{Guid.NewGuid()}";
        using var ingestion = app.CreateHttpClient("ingestion");
        var alert = new
        {
            sourceAlertId = Guid.NewGuid().ToString(),
            entity = new { kind = "device", id = device },
            title = "Ransomware note found",
            severity = "high",
            occurredAt = DateTimeOffset.UtcNow,
        };
        using var posted = await ingestion.PostAsJsonAsync("/tenants/tenant-approves/alerts", alert, timeout.Token);
        Assert.Equal(HttpStatusCode.Accepted, posted.StatusCode);

        using var analyst = app.CreateHttpClient("analyst");
        var held = await HeldActionOnAsync(analyst, "tenant-approves", device, timeout.Token);
        using var approved = await analyst.PostAsJsonAsync(
            $"/tenants/tenant-approves/response-actions/{held.Id}/approve", new { analyst = "alice@sentra.example" }, timeout.Token);
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);

        var database = await app.GetConnectionStringAsync("sentra", timeout.Token);
        Assert.Equal("Executed", await StatusOnceAsync(database!, held.Id, "Executed", timeout.Token));
    }

    [Fact]
    public async Task A_posted_alert_is_counted_in_the_tenants_metrics_that_the_analyst_api_serves()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        Assert.Contains(builder.Resources, resource => resource.Name == "projections");
        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("ingestion", timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("analyst", timeout.Token);
        await app.ResourceNotifications.WaitForResourceAsync("projections", KnownResourceStates.Running, timeout.Token);

        var tenant = $"tenant-counted-{Guid.NewGuid():N}";
        using var ingestion = app.CreateHttpClient("ingestion");
        var alert = new
        {
            sourceAlertId = Guid.NewGuid().ToString(),
            entity = new { kind = "user", id = "ada@contoso.example" },
            title = "Sign-in from a new country",
            severity = "high",
            occurredAt = DateTimeOffset.UtcNow,
        };
        using var posted = await ingestion.PostAsJsonAsync($"/tenants/{tenant}/alerts", alert, timeout.Token);
        Assert.Equal(HttpStatusCode.Accepted, posted.StatusCode);

        using var analyst = app.CreateHttpClient("analyst");
        var metrics = await MetricsWithAVerdictAsync(analyst, tenant, timeout.Token);
        Assert.Equal((1, 1), (metrics.IncidentsOpened, metrics.Benign + metrics.Suspicious + metrics.Malicious));
        Assert.NotNull(metrics.AverageSecondsToVerdict);
    }

    // Polls, because the incident is triaged after the settle delay and the facts reach the Projection Worker through Kafka.
    private static async Task<Metrics> MetricsWithAVerdictAsync(HttpClient analyst, string tenantId, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(2);
        while (DateTime.UtcNow < deadline)
        {
            var metrics = await analyst.GetFromJsonAsync<Metrics>($"/tenants/{tenantId}/metrics", ct);
            if (metrics!.AverageSecondsToVerdict is not null)
            {
                return metrics;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
        }

        throw new TimeoutException($"{tenantId} had no verdict in its metrics after two minutes.");
    }

    private sealed record Metrics(int IncidentsOpened, int Benign, int Suspicious, int Malicious, double? AverageSecondsToVerdict);

    // Polls, because the alert is triaged after the settle delay and the held action travels through Kafka twice.
    private static async Task<HeldAction> HeldActionOnAsync(HttpClient analyst, string tenantId, string entityId, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(2);
        while (DateTime.UtcNow < deadline)
        {
            var listed = await analyst.GetFromJsonAsync<List<HeldAction>>($"/tenants/{tenantId}/response-actions", ct);
            if (listed!.SingleOrDefault(action => action.EntityId == entityId) is { } held)
            {
                return held;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
        }

        throw new TimeoutException($"No action on {entityId} awaited approval after two minutes.");
    }

    // Polls, because the decision travels through Kafka before the worker applies it.
    // Returns the status once it is the wanted one, or the last one seen after a minute.
    private static async Task<string> StatusOnceAsync(string database, Guid actionId, string wanted, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select status from response.response_actions where id = @id", connection);
        command.Parameters.AddWithValue("id", actionId);
        var status = string.Empty;
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(1);
        while (status != wanted && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            status = (string)(await command.ExecuteScalarAsync(ct))!;
        }

        return status;
    }

    private sealed record HeldAction(Guid Id, string EntityId);

    // Polls, because the worker triages an incident only after it has been quiet for the settle delay.
    private static async Task<string?> FirstReasonOfTheVerdictAsync(string database, string entityId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "select verdict_reasons[1] from incidents.incidents where entity_id = @entity and verdict_kind is not null", connection);
        command.Parameters.AddWithValue("entity", entityId);
        string? reason = null;
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(1);
        while (reason is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            reason = (string?)await command.ExecuteScalarAsync(ct);
        }

        return reason;
    }

    // Polls, because the alert travels through Kafka before the worker stores the incident.
    private static async Task<long> IncidentsAboutAsync(string database, string entityId, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("select count(*) from incidents.incidents where entity_id = @entity", connection);
        command.Parameters.AddWithValue("entity", entityId);
        var incidents = 0L;
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(1);
        while (incidents == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            incidents = (long)(await command.ExecuteScalarAsync(ct))!;
        }

        return incidents;
    }

    // The settings of the Pipeline Worker name the agent and Claude, and its user secrets may hold a real key.
    [Fact]
    public async Task Host_runs_the_web_app_and_it_passes_calls_on_to_both_apis()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(StartupTimeout);
        await using var builder = await HostWithTriageByRulesAsync(timeout.Token);
        Assert.Contains(builder.Resources, resource => resource.Name == "web");

        await using var app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("web", timeout.Token);

        using var web = app.CreateHttpClient("web");
        var page = await web.GetStringAsync(new Uri("/", UriKind.Relative), timeout.Token);
        using var incidents = await web.GetAsync(new Uri("/api/analyst/tenants/tenant-a/incidents", UriKind.Relative), timeout.Token);
        using var refused = await web.PostAsJsonAsync("/api/ingestion/tenants/tenant-a/alerts", new { }, timeout.Token);

        Assert.Contains("<div id=\"root\">", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, incidents.StatusCode);
        // Only the Ingestion API answers an alert without content like this, so the call reached it.
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    // These tests reach no model: the rules decide, and with the key blanked a worker that missed
    // the first two settings would refuse to start.
    private static async Task<IDistributedApplicationTestingBuilder> HostWithTriageByRulesAsync(CancellationToken ct)
    {
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Sentra_AppHost>(ct);
        var pipeline = builder.Resources.OfType<IResourceWithEnvironment>().Single(resource => resource.Name == "pipeline");
        builder.CreateResourceBuilder(pipeline)
            .WithEnvironment("Incidents__Triage__Engine", "Rules")
            .WithEnvironment("Incidents__Triage__Model__Provider", "Ollama")
            .WithEnvironment("Incidents__Triage__Claude__ApiKey", string.Empty);
        return builder;
    }
}
