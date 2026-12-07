using Sentra.Contracts;
using Sentra.Projections.Metrics;

namespace Sentra.Tests.Projections;

[Collection(ProjectionWorkerTests.Name)]
public sealed class TenantMetricsTests(ProjectionWorkerFixture fixture)
{
    private static readonly DateTimeOffset Opened = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Incidents_and_verdicts_of_one_tenant_become_its_numbers()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenant = new TenantId($"numbers-{Guid.NewGuid():N}");
        var other = new TenantId($"other-{Guid.NewGuid():N}");
        await OpenAndTriageAsync(tenant, "suspicious", TimeSpan.FromSeconds(30), ct);
        await OpenAndTriageAsync(tenant, "malicious", TimeSpan.FromSeconds(90), ct);
        await OpenAsync(tenant, Guid.NewGuid(), "device", "laptop-7", ct);
        await OpenAndTriageAsync(other, "benign", TimeSpan.FromSeconds(10), ct);

        var expected = new TenantMetrics(
            IncidentsOpened: 3, Benign: 0, Suspicious: 1, Malicious: 1, AverageTimeToVerdict: TimeSpan.FromSeconds(60));
        var metrics = await ProjectionWorkerFixture.MetricsOnceAsync(fixture.Worker, tenant, m => m == expected, ct);

        Assert.Equal(expected, metrics);
    }

    [Fact]
    public async Task A_redelivered_event_does_not_count_twice()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenant = new TenantId($"redelivered-{Guid.NewGuid():N}");
        var incidentId = Guid.NewGuid();
        var opened = new IncidentOpened(tenant, incidentId, "user", "ada", Guid.NewGuid(), Opened, Opened.AddMinutes(5));
        var triaged = Triaged(tenant, incidentId, "user", "ada", "malicious", Opened.AddSeconds(20));

        // Published twice, each a message of its own: the inbox cannot tell them apart, only the read model can.
        await fixture.PublishAsync(opened, tenant, "user", "ada", ct);
        await fixture.PublishAsync(triaged, tenant, "user", "ada", ct);
        await fixture.PublishAsync(opened, tenant, "user", "ada", ct);
        await fixture.PublishAsync(triaged, tenant, "user", "ada", ct);
        await OpenAndTriageAsync(tenant, "benign", TimeSpan.FromSeconds(20), ct);

        // The marker incident comes after the duplicates on another key; once it is counted, wait for stragglers too.
        await ProjectionWorkerFixture.MetricsOnceAsync(fixture.Worker, tenant, m => m.Benign == 1, ct);
        await Task.Delay(TimeSpan.FromSeconds(2), ct);
        var metrics = await ProjectionWorkerFixture.MetricsAsync(fixture.Worker, tenant, ct);

        Assert.Equal(new TenantMetrics(2, 1, 0, 1, TimeSpan.FromSeconds(20)), metrics);
    }

    [Fact]
    public async Task A_rebuild_from_the_start_of_the_topic_ends_with_the_same_numbers()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenant = new TenantId($"rebuilt-{Guid.NewGuid():N}");
        await OpenAndTriageAsync(tenant, "suspicious", TimeSpan.FromSeconds(15), ct);
        await OpenAndTriageAsync(tenant, "benign", TimeSpan.FromSeconds(45), ct);
        var expected = new TenantMetrics(2, 1, 1, 0, TimeSpan.FromSeconds(30));
        var built = await ProjectionWorkerFixture.MetricsOnceAsync(fixture.Worker, tenant, m => m == expected, ct);

        var rebuild = await fixture.StartRebuildAsync($"rebuild_{Guid.NewGuid():N}", $"sentra-projections-rebuild-{Guid.NewGuid():N}", ct);
        var rebuilt = await ProjectionWorkerFixture.MetricsOnceAsync(rebuild, tenant, m => m == expected, ct);

        Assert.Equal(expected, built);
        Assert.Equal(built, rebuilt);
    }

    [Fact]
    public async Task A_fact_that_breaks_the_contract_is_set_aside_and_the_facts_behind_it_still_count()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenant = new TenantId($"broken-{Guid.NewGuid():N}");
        var incidentId = Guid.NewGuid();
        await fixture.PublishAsync(Triaged(tenant, incidentId, "user", "eve", " ", Opened.AddSeconds(5)), tenant, "user", "eve", ct);
        await OpenAndTriageAsync(tenant, "suspicious", TimeSpan.FromSeconds(5), ct);

        await ProjectionWorkerFixture.MetricsOnceAsync(fixture.Worker, tenant, m => m.Suspicious == 1, ct);

        Assert.Equal(1, await fixture.DeadLettersOnceAsync(tenant, 1, ct));
    }

    [Fact]
    public async Task A_tenant_with_nothing_yet_has_zero_numbers()
    {
        var ct = TestContext.Current.CancellationToken;

        var metrics = await ProjectionWorkerFixture.MetricsAsync(fixture.Worker, new TenantId($"empty-{Guid.NewGuid():N}"), ct);

        Assert.Equal(new TenantMetrics(0, 0, 0, 0, null), metrics);
    }

    private async Task OpenAndTriageAsync(TenantId tenant, string verdict, TimeSpan timeToVerdict, CancellationToken ct)
    {
        var incidentId = Guid.NewGuid();
        var entityId = $"user-{incidentId:N}";
        await OpenAsync(tenant, incidentId, "user", entityId, ct);
        await fixture.PublishAsync(Triaged(tenant, incidentId, "user", entityId, verdict, Opened + timeToVerdict), tenant, "user", entityId, ct);
    }

    private Task OpenAsync(TenantId tenant, Guid incidentId, string entityKind, string entityId, CancellationToken ct) =>
        fixture.PublishAsync(
            new IncidentOpened(tenant, incidentId, entityKind, entityId, Guid.NewGuid(), Opened, Opened.AddMinutes(5)),
            tenant, entityKind, entityId, ct);

    private static IncidentTriaged Triaged(
        TenantId tenant, Guid incidentId, string entityKind, string entityId, string verdict, DateTimeOffset at) =>
        new(tenant, incidentId, entityKind, entityId, verdict, 0.8, ["test"], at, [], TriageDeciders.Rules);
}
