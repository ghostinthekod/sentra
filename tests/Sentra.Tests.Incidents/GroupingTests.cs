using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sentra.Contracts;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class GroupingTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ReadTopicFor = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task The_first_alert_about_an_entity_opens_an_incident_and_announces_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var alert = Alert("tenant-opens", "alice@contoso.example", Nine);

        await worker.PublishAsync(alert, ct);

        var incident = Assert.Single(await worker.IncidentsOnceAlertIsHandledAsync("tenant-opens", alert.AlertId, ct));
        Assert.Equal(("User", "alice@contoso.example"), (incident.EntityKind, incident.EntityId));
        Assert.Equal((Nine, Nine + PipelineWorkerFixture.Window), (incident.OpenedAt, incident.WindowEndsAt));

        var record = Assert.Single(worker.RecordsContaining(Topics.Incidents, "sentra.incident-opened", incident.Id.ToString(), ReadTopicFor));
        Assert.Equal("tenant-opens:user:alice@contoso.example", record.Message.Key);
        var opened = JsonSerializer.Deserialize<IncidentOpened>(record.Message.Value, JsonSerializerOptions.Web)!;
        Assert.Equal(
            new IncidentOpened(new TenantId("tenant-opens"), incident.Id, "user", "alice@contoso.example", alert.AlertId, Nine, Nine + PipelineWorkerFixture.Window),
            opened);
    }

    [Fact]
    public async Task A_later_alert_inside_the_window_joins_the_incident_without_a_second_announcement()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = Alert("tenant-joins", "bob@contoso.example", Nine);
        var second = Alert("tenant-joins", "bob@contoso.example", Nine.AddMinutes(29));

        await worker.PublishAsync(first, ct);
        await worker.PublishAsync(second, ct);

        var incident = Assert.Single(await worker.IncidentsOnceAlertIsHandledAsync("tenant-joins", second.AlertId, ct));
        Assert.Equal(new[] { first.AlertId, second.AlertId }.Order(), incident.AlertIds.Order());
        Assert.Single(worker.MessagesAbout<IncidentOpened>(Topics.Incidents, "sentra.incident-opened", "tenant-joins", ReadTopicFor));
    }

    [Fact]
    public async Task An_alert_after_the_window_opens_a_new_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = Alert("tenant-window", "carol@contoso.example", Nine);
        var late = Alert("tenant-window", "carol@contoso.example", Nine + PipelineWorkerFixture.Window);

        await worker.PublishAsync(first, ct);
        await worker.PublishAsync(late, ct);

        var incidents = await worker.IncidentsOnceAlertIsHandledAsync("tenant-window", late.AlertId, ct);
        Assert.Equal(2, incidents.Count);
        Assert.Equal([first.AlertId], incidents[0].AlertIds);
        Assert.Equal([late.AlertId], incidents[1].AlertIds);
    }

    [Fact]
    public async Task The_same_entity_id_in_two_tenants_gives_two_incidents()
    {
        var ct = TestContext.Current.CancellationToken;
        var inTenantA = Alert("tenant-a", "shared@contoso.example", Nine);
        var inTenantB = Alert("tenant-b", "shared@contoso.example", Nine.AddMinutes(1));

        await worker.PublishAsync(inTenantA, ct);
        await worker.PublishAsync(inTenantB, ct);

        var ofTenantA = Assert.Single(await worker.IncidentsOnceAlertIsHandledAsync("tenant-a", inTenantA.AlertId, ct));
        var ofTenantB = Assert.Single(await worker.IncidentsOnceAlertIsHandledAsync("tenant-b", inTenantB.AlertId, ct));
        Assert.Equal([inTenantA.AlertId], ofTenantA.AlertIds);
        Assert.Equal([inTenantB.AlertId], ofTenantB.AlertIds);
    }

    [Fact]
    public async Task An_alert_announced_twice_is_in_its_incident_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var alert = Alert("tenant-twice", "dave@contoso.example", Nine);
        var next = Alert("tenant-twice", "dave@contoso.example", Nine.AddMinutes(1));

        await worker.PublishAsync(alert, ct);
        await worker.PublishAsync(alert, ct);
        await worker.PublishAsync(next, ct);

        var incident = Assert.Single(await worker.IncidentsOnceAlertIsHandledAsync("tenant-twice", next.AlertId, ct));
        Assert.Equal(new[] { alert.AlertId, next.AlertId }.Order(), incident.AlertIds.Order());
    }

    [Fact]
    public async Task An_alert_announced_again_after_a_newer_incident_opened_stays_in_its_first_incident_only()
    {
        var ct = TestContext.Current.CancellationToken;
        var early = Alert("tenant-again", "erin@contoso.example", Nine);
        var afterTheWindow = Alert("tenant-again", "erin@contoso.example", Nine + PipelineWorkerFixture.Window);
        var last = Alert("tenant-again", "erin@contoso.example", Nine + PipelineWorkerFixture.Window + TimeSpan.FromMinutes(1));

        await worker.PublishAsync(early, ct);
        await worker.PublishAsync(afterTheWindow, ct);
        await worker.PublishAsync(early, ct);
        await worker.PublishAsync(last, ct);

        var incidents = await worker.IncidentsOnceAlertIsHandledAsync("tenant-again", last.AlertId, ct);
        Assert.Equal(2, incidents.Count);
        Assert.Equal([early.AlertId], incidents[0].AlertIds);
        Assert.Equal(new[] { afterTheWindow.AlertId, last.AlertId }.Order(), incidents[1].AlertIds.Order());
    }

    [Fact]
    public async Task The_worker_keeps_every_table_inside_its_own_schemas()
    {
        var ct = TestContext.Current.CancellationToken;

        Assert.Empty(await worker.TablesOutsideSchemasAsync(["incidents", "wolverine_incidents"], ct));
    }

    [Fact]
    public async Task A_window_without_length_stops_the_worker_from_starting()
    {
        var ct = TestContext.Current.CancellationToken;
        using var misconfigured = worker.BuildWorker(TimeSpan.Zero, PipelineWorkerFixture.SettleDelay);

        await Assert.ThrowsAsync<OptionsValidationException>(() => misconfigured.StartAsync(ct));
    }

    [Fact]
    public async Task A_settle_delay_without_length_stops_the_worker_from_starting()
    {
        var ct = TestContext.Current.CancellationToken;
        using var misconfigured = worker.BuildWorker(PipelineWorkerFixture.Window, TimeSpan.Zero);

        await Assert.ThrowsAsync<OptionsValidationException>(() => misconfigured.StartAsync(ct));
    }

    private static AlertReceived Alert(string tenantId, string userId, DateTimeOffset receivedAt) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "user", userId,
            "Many failed sign-ins", "medium", receivedAt.AddMinutes(-2), receivedAt);
}
