using System.Net;
using Sentra.Contracts;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class EscalationListTests(AnalystApi api)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_escalated_incident_appears_in_its_tenants_list_of_open_escalations()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalated = Escalated("tenant-listed", "bob@contoso.example", Nine);

        await PublishAsync(escalated, ct);

        var listed = Assert.Single(await api.OpenEscalationsOnceAsync("tenant-listed", expected: 1, ct));
        Assert.Equal(
            (escalated.IncidentId, "user", "bob@contoso.example", 0.6, Nine),
            (listed.IncidentId, listed.EntityKind, listed.EntityId, listed.Confidence, listed.EscalatedAt));
        Assert.Equal(["No earlier sign-in from Nigeria"], listed.Reasons);
        Assert.NotEqual(Guid.Empty, listed.Id);
    }

    [Fact]
    public async Task An_escalation_of_one_tenant_never_appears_in_another_tenants_list()
    {
        var ct = TestContext.Current.CancellationToken;
        await PublishAsync(Escalated("tenant-with-one", "bob@contoso.example", Nine), ct);
        await api.OpenEscalationsOnceAsync("tenant-with-one", expected: 1, ct);

        Assert.Empty(await api.OpenEscalationsAsync("tenant-with-none", ct));
    }

    [Fact]
    public async Task An_incident_escalated_twice_is_listed_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalated = Escalated("tenant-told-twice", "bob@contoso.example", Nine);
        await PublishAsync(escalated, ct);
        await PublishAsync(escalated with { EscalatedAt = Nine.AddMinutes(5) }, ct);

        // Messages about one entity are handled in order: once this later incident is listed, both of the above have been handled.
        await PublishAsync(Escalated("tenant-told-twice", "bob@contoso.example", Nine.AddMinutes(10)), ct);

        var listed = await api.OpenEscalationsOnceAsync("tenant-told-twice", expected: 2, ct);
        Assert.Single(listed, escalation => escalation.IncidentId == escalated.IncidentId);
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-told-twice", ct));
    }

    [Fact]
    public async Task Open_escalations_are_listed_newest_first()
    {
        var ct = TestContext.Current.CancellationToken;
        await PublishAsync(Escalated("tenant-in-order", "alice@contoso.example", Nine), ct);
        await PublishAsync(Escalated("tenant-in-order", "bob@contoso.example", Nine.AddMinutes(20)), ct);
        await PublishAsync(Escalated("tenant-in-order", "carol@contoso.example", Nine.AddMinutes(10)), ct);

        var listed = await api.OpenEscalationsOnceAsync("tenant-in-order", expected: 3, ct);

        Assert.Equal(["bob@contoso.example", "carol@contoso.example", "alice@contoso.example"], listed.Select(escalation => escalation.EntityId));
    }

    [Fact]
    public async Task Other_messages_about_incidents_are_passed_over()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenantId = new TenantId("tenant-other-messages");
        var triaged = new IncidentTriaged(tenantId, Guid.CreateVersion7(), "user", "bob@contoso.example", "malicious", 0.9, ["A reason"], Nine);
        await api.PublishAsync(triaged, tenantId, "user", "bob@contoso.example", ct);

        await PublishAsync(Escalated("tenant-other-messages", "bob@contoso.example", Nine), ct);

        Assert.Single(await api.OpenEscalationsOnceAsync("tenant-other-messages", expected: 1, ct));
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-other-messages", ct));
    }

    [Fact]
    public async Task An_announcement_that_lost_the_race_to_another_for_the_same_incident_is_taken_as_handled()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalated = Escalated("tenant-raced", "bob@contoso.example", Nine);
        await PublishAsync(escalated, ct);
        await api.OpenEscalationsOnceAsync("tenant-raced", expected: 1, ct);

        api.MissTheNextCheckFor(escalated.IncidentId);
        await PublishAsync(escalated, ct);
        await PublishAsync(Escalated("tenant-raced", "bob@contoso.example", Nine.AddMinutes(10)), ct);

        var listed = await api.OpenEscalationsOnceAsync("tenant-raced", expected: 2, ct);
        Assert.Single(listed, escalation => escalation.IncidentId == escalated.IncidentId);
        Assert.Equal(0, await api.CountDeadLettersAsync("tenant-raced", ct));
    }

    [Fact]
    public async Task An_escalation_about_a_device_is_listed_as_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalated = Escalated("tenant-with-a-device", "laptop-17", Nine) with { EntityKind = "device" };

        await PublishAsync(escalated, ct);

        var listed = Assert.Single(await api.OpenEscalationsOnceAsync("tenant-with-a-device", expected: 1, ct));
        Assert.Equal(("device", "laptop-17"), (listed.EntityKind, listed.EntityId));
    }

    [Fact]
    public async Task An_announcement_about_a_kind_of_entity_the_api_does_not_know_is_set_aside()
    {
        var ct = TestContext.Current.CancellationToken;
        await PublishAsync(Escalated("tenant-with-a-printer", "printer-3", Nine) with { EntityKind = "printer" }, ct);

        // Same key, so handled after the broken one.
        await PublishAsync(Escalated("tenant-with-a-printer", "printer-3", Nine.AddMinutes(10)) with { EntityKind = "device" }, ct);

        var listed = Assert.Single(await api.OpenEscalationsOnceAsync("tenant-with-a-printer", expected: 1, ct));
        Assert.Equal("device", listed.EntityKind);
        Assert.Equal(1, await api.CountDeadLettersAsync("tenant-with-a-printer", ct));
    }

    [Theory]
    [InlineData("%20")]
    [InlineData("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public async Task A_tenant_id_that_cannot_be_one_is_refused(string tenantId)
    {
        var response = await api.Client.GetAsync(new Uri($"/tenants/{tenantId}/escalations", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private Task PublishAsync(IncidentEscalated escalated, CancellationToken ct) =>
        api.PublishAsync(escalated, escalated.TenantId, escalated.EntityKind, escalated.EntityId, ct);

    private static IncidentEscalated Escalated(string tenantId, string userId, DateTimeOffset at) =>
        new(new TenantId(tenantId), Guid.CreateVersion7(), "user", userId, 0.6, ["No earlier sign-in from Nigeria"], at);
}
