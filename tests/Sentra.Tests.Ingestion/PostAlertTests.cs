using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Sentra.Contracts;

namespace Sentra.Tests.Ingestion;

public sealed class PostAlertTests(IngestionApi api) : IClassFixture<IngestionApi>
{
    private static readonly DateTimeOffset OccurredAt = IngestionApi.Now.AddMinutes(-3);

    [Fact]
    public async Task A_well_formed_alert_is_accepted_and_stored_for_its_tenant()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceAlertId = Guid.NewGuid().ToString();

        using var response = await api.Client.PostAsJsonAsync("/tenants/tenant-a/alerts", WellFormedAlert(sourceAlertId), ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(["tenant-a"], await api.TenantsOfStoredAlertsAsync(sourceAlertId, ct));
    }

    [Fact]
    public async Task An_accepted_alert_is_announced_on_the_alerts_topic_keyed_by_tenant_and_entity()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceAlertId = Guid.NewGuid().ToString();

        using var response = await api.Client.PostAsJsonAsync("/tenants/tenant-a/alerts", WellFormedAlert(sourceAlertId), ct);

        var record = Assert.Single(api.RecordsContaining("sentra.alerts", sourceAlertId, TimeSpan.FromSeconds(15)));
        Assert.Equal("tenant-a:user:alice@tenant-a.example", record.Message.Key);
        Assert.Equal("sentra.alert-received", Encoding.UTF8.GetString(record.Message.Headers.GetLastBytes("message-type")));
        var announced = JsonSerializer.Deserialize<AlertReceived>(record.Message.Value, JsonSerializerOptions.Web);
        Assert.NotNull(announced);
        Assert.Equal(new TenantId("tenant-a"), announced.TenantId);
        Assert.Equal(sourceAlertId, announced.SourceAlertId);
        Assert.Equal("high", announced.Severity);
        Assert.NotEqual(Guid.Empty, announced.AlertId);
        Assert.Equal(("user", "alice@tenant-a.example"), (announced.EntityKind, announced.EntityId));
        Assert.Equal("Sign-in from an unfamiliar location", announced.Title);
        Assert.Equal(OccurredAt, announced.OccurredAt);
        Assert.Equal(IngestionApi.Now, announced.ReceivedAt);
        Assert.DoesNotContain("partitionKey", record.Message.Value, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("%20")]
    [InlineData("a-tenant-id-that-is-much-longer-than-any-tenant-id-may-be-0123456789-0123456789-0123456789-0123456789-0123456789")]
    public async Task An_alert_for_a_tenant_id_that_cannot_exist_is_refused(string tenantInRoute)
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceAlertId = Guid.NewGuid().ToString();

        using var response = await api.Client.PostAsJsonAsync($"/tenants/{tenantInRoute}/alerts", WellFormedAlert(sourceAlertId), ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(await api.TenantsOfStoredAlertsAsync(sourceAlertId, ct));
    }

    [Fact]
    public async Task The_module_keeps_every_table_inside_its_own_schemas()
    {
        var ct = TestContext.Current.CancellationToken;

        Assert.Empty(await api.TablesOutsideSchemasAsync(["ingestion", "wolverine_ingestion"], ct));
    }

    [Fact]
    public async Task A_malformed_alert_is_refused_and_nothing_is_stored_or_announced()
    {
        var ct = TestContext.Current.CancellationToken;
        var sourceAlertId = Guid.NewGuid().ToString();
        var malformed = new { sourceAlertId, entity = new { kind = "printer", id = "p-1" }, severity = "urgent" };

        using var response = await api.Client.PostAsJsonAsync("/tenants/tenant-a/alerts", malformed, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadAsStringAsync(ct);
        Assert.Contains("Title", problem, StringComparison.Ordinal);
        Assert.Contains("Severity", problem, StringComparison.Ordinal);
        Assert.Contains("Kind", problem, StringComparison.Ordinal);
        Assert.Empty(await api.TenantsOfStoredAlertsAsync(sourceAlertId, ct));
        Assert.Empty(api.RecordsContaining("sentra.alerts", sourceAlertId, TimeSpan.FromSeconds(5)));
    }

    private static object WellFormedAlert(string sourceAlertId) => new
    {
        sourceAlertId,
        entity = new { kind = "user", id = "alice@tenant-a.example" },
        title = "Sign-in from an unfamiliar location",
        severity = "high",
        occurredAt = OccurredAt,
    };
}
