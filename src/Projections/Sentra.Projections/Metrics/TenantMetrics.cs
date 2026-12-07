namespace Sentra.Projections.Metrics;

/// <summary>A tenant's numbers, counted from its incidents' rows when read. The time to verdict is unknown until an incident has one.</summary>
public sealed record TenantMetrics(int IncidentsOpened, int Benign, int Suspicious, int Malicious, TimeSpan? AverageTimeToVerdict);
