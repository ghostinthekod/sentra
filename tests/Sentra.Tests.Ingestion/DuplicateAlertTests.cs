using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Sentra.Tests.Ingestion;

public sealed class DuplicateAlertTests(IngestionApi api) : IClassFixture<IngestionApi>
{
    private const int ConcurrentPosts = 40;

    private static readonly TimeSpan ReadTopicFor = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task The_same_alert_posted_again_is_answered_as_already_received_and_changes_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var alert = Alert(Guid.NewGuid().ToString());

        using var first = await api.Client.PostAsJsonAsync("/tenants/tenant-a/alerts", alert, ct);
        using var second = await api.Client.PostAsJsonAsync("/tenants/tenant-a/alerts", alert, ct);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal("accepted", await StatusOfAsync(first, ct));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("alreadyReceived", await StatusOfAsync(second, ct));
        Assert.Single(await api.TenantsOfStoredAlertsAsync(alert.SourceAlertId, ct));
        Assert.Single(api.RecordsContaining("sentra.alerts", alert.SourceAlertId, ReadTopicFor));
    }

    [Fact]
    public async Task Two_tenants_may_use_the_same_source_alert_id()
    {
        var ct = TestContext.Current.CancellationToken;
        var alert = Alert(Guid.NewGuid().ToString());

        using var first = await api.Client.PostAsJsonAsync("/tenants/tenant-a/alerts", alert, ct);
        using var second = await api.Client.PostAsJsonAsync("/tenants/tenant-b/alerts", alert, ct);

        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal(["tenant-a", "tenant-b"], (await api.TenantsOfStoredAlertsAsync(alert.SourceAlertId, ct)).Order());
        Assert.Equal(2, api.RecordsContaining("sentra.alerts", alert.SourceAlertId, ReadTopicFor).Count);
    }

    [Fact]
    public async Task Identical_alerts_arriving_at_the_same_moment_give_one_alert_and_one_event()
    {
        var ct = TestContext.Current.CancellationToken;
        var alert = Alert(Guid.NewGuid().ToString());

        var responses = await Task.WhenAll(
            Enumerable.Range(0, ConcurrentPosts).Select(_ => Task.Run(() => api.Client.PostAsJsonAsync("/tenants/tenant-a/alerts", alert, ct), ct)));

        var statuses = responses.Select(response => response.StatusCode).ToList();
        Array.ForEach(responses, response => response.Dispose());
        Assert.Single(statuses, HttpStatusCode.Accepted);
        Assert.Equal(ConcurrentPosts - 1, statuses.Count(status => status == HttpStatusCode.OK));
        Assert.Single(await api.TenantsOfStoredAlertsAsync(alert.SourceAlertId, ct));
        Assert.Single(api.RecordsContaining("sentra.alerts", alert.SourceAlertId, ReadTopicFor));
    }

    private static async Task<string?> StatusOfAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        return (string?)body?["status"];
    }

    private static AlertBody Alert(string sourceAlertId) =>
        new(sourceAlertId, new EntityBody("user", "bob@tenant-a.example"), "Many failed sign-ins", "medium", IngestionApi.Now.AddMinutes(-3));

    private sealed record AlertBody(string SourceAlertId, EntityBody Entity, string Title, string Severity, DateTimeOffset OccurredAt);

    private sealed record EntityBody(string Kind, string Id);
}
