using Sentra.Contracts;

namespace Sentra.Projections.Metrics;

/// <summary>
/// What the read model knows of one incident. Every change keeps the earliest or the latest of what it has seen,
/// so the same event taken twice, or events taken out of order, leave the same row (ADR 0022).
/// </summary>
public sealed class IncidentMetrics
{
    private IncidentMetrics(TenantId tenantId, Guid incidentId)
    {
        TenantId = tenantId;
        IncidentId = incidentId;
    }

    public TenantId TenantId { get; private set; }

    public Guid IncidentId { get; private set; }

    public DateTimeOffset? OpenedAt { get; private set; }

    /// <summary>The latest verdict: benign, suspicious or malicious.</summary>
    public string? Verdict { get; private set; }

    public DateTimeOffset? FirstVerdictAt { get; private set; }

    public DateTimeOffset? LatestVerdictAt { get; private set; }

    /// <summary>From opening to the first verdict, once both are known.</summary>
    public TimeSpan? TimeToVerdict => FirstVerdictAt - OpenedAt;

    public static IncidentMetrics For(TenantId tenantId, Guid incidentId) => new(tenantId, incidentId);

    public void RecordOpening(DateTimeOffset openedAt) => OpenedAt = Earliest(OpenedAt, openedAt);

    public void RecordVerdict(string verdict, DateTimeOffset triagedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verdict);
        FirstVerdictAt = Earliest(FirstVerdictAt, triagedAt);
        if (LatestVerdictAt is null || triagedAt >= LatestVerdictAt)
        {
            Verdict = verdict;
            LatestVerdictAt = triagedAt;
        }
    }

    private static DateTimeOffset Earliest(DateTimeOffset? known, DateTimeOffset seen) =>
        known is { } earlier && earlier <= seen ? earlier : seen;
}
