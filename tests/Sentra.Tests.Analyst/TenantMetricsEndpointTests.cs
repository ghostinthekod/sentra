using System.Net;
using System.Net.Http.Json;
using Npgsql;

namespace Sentra.Tests.Analyst;

/// <summary>
/// The Analyst API serves the numbers the Projection Worker keeps (ADR 0022). The worker is not running here:
/// the test writes the read model's rows as the worker would.
/// </summary>
[Collection(AnalystApiTests.Name)]
public sealed class TenantMetricsEndpointTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_metrics_of_a_tenant_count_only_its_own_incidents()
    {
        var ct = TestContext.Current.CancellationToken;
        await WriteIncidentMetricsAsync("metrics-tenant", Nine, "malicious", Nine.AddSeconds(30), ct);
        await WriteIncidentMetricsAsync("metrics-tenant", Nine, "benign", Nine.AddSeconds(90), ct);
        await WriteIncidentMetricsAsync("metrics-tenant", Nine, null, null, ct);
        await WriteIncidentMetricsAsync("metrics-other", Nine, "suspicious", Nine.AddSeconds(10), ct);

        var metrics = await api.Client.GetFromJsonAsync<TenantMetricsResponse>("/tenants/metrics-tenant/metrics", ct);

        Assert.Equal(new TenantMetricsResponse(3, 1, 0, 1, 60), metrics);
    }

    [Fact]
    public async Task A_tenant_with_no_incidents_has_zero_metrics_and_no_time_to_verdict()
    {
        var ct = TestContext.Current.CancellationToken;

        var metrics = await api.Client.GetFromJsonAsync<TenantMetricsResponse>("/tenants/metrics-nobody/metrics", ct);

        Assert.Equal(new TenantMetricsResponse(0, 0, 0, 0, null), metrics);
    }

    [Fact]
    public async Task A_blank_tenant_is_refused()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await api.Client.GetAsync(new Uri("/tenants/%20/metrics", UriKind.Relative), ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task WriteIncidentMetricsAsync(
        string tenantId, DateTimeOffset openedAt, string? verdict, DateTimeOffset? firstVerdictAt, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(api.DatabaseConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """
            insert into projections.incident_metrics (tenant_id, incident_id, opened_at, verdict, first_verdict_at, latest_verdict_at)
            values (@tenant, @incident, @opened, @verdict, @first, @first)
            """,
            connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("incident", Guid.NewGuid());
        command.Parameters.AddWithValue("opened", openedAt);
        command.Parameters.AddWithValue("verdict", (object?)verdict ?? DBNull.Value);
        command.Parameters.AddWithValue("first", (object?)firstVerdictAt ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(ct);
    }

    private sealed record TenantMetricsResponse(
        int IncidentsOpened, int Benign, int Suspicious, int Malicious, double? AverageSecondsToVerdict);
}
