using Sentra.Contracts;
using Sentra.Projections.Metrics;

namespace Sentra.Tests.Projections;

/// <summary>How one incident's row in the read model takes the events about it, in any order and any number of times.</summary>
public sealed class IncidentMetricsTests
{
    private static readonly TenantId Tenant = new("contoso");
    private static readonly Guid IncidentId = Guid.NewGuid();
    private static readonly DateTimeOffset Opened = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_opened_incident_has_no_verdict_yet()
    {
        var metrics = IncidentMetrics.For(Tenant, IncidentId);

        metrics.RecordOpening(Opened);

        Assert.Equal(Opened, metrics.OpenedAt);
        Assert.Null(metrics.Verdict);
        Assert.Null(metrics.TimeToVerdict);
    }

    [Fact]
    public void The_time_to_verdict_runs_from_opening_to_the_first_verdict()
    {
        var metrics = IncidentMetrics.For(Tenant, IncidentId);

        metrics.RecordOpening(Opened);
        metrics.RecordVerdict("suspicious", Opened.AddSeconds(40));
        metrics.RecordVerdict("malicious", Opened.AddSeconds(90));

        Assert.Equal(TimeSpan.FromSeconds(40), metrics.TimeToVerdict);
        Assert.Equal("malicious", metrics.Verdict);
    }

    [Fact]
    public void A_redelivered_or_late_event_changes_nothing()
    {
        var metrics = IncidentMetrics.For(Tenant, IncidentId);

        metrics.RecordVerdict("malicious", Opened.AddSeconds(90));
        metrics.RecordOpening(Opened);
        metrics.RecordVerdict("suspicious", Opened.AddSeconds(40));
        metrics.RecordVerdict("malicious", Opened.AddSeconds(90));
        metrics.RecordOpening(Opened);

        Assert.Equal(Opened, metrics.OpenedAt);
        Assert.Equal(TimeSpan.FromSeconds(40), metrics.TimeToVerdict);
        Assert.Equal("malicious", metrics.Verdict);
    }

    [Fact]
    public void A_blank_verdict_breaks_the_contract_and_is_refused()
    {
        var metrics = IncidentMetrics.For(Tenant, IncidentId);

        Assert.Throws<ArgumentException>(() => metrics.RecordVerdict(" ", Opened));
        Assert.Null(metrics.Verdict);
    }
}
