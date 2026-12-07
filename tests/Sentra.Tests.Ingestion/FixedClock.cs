namespace Sentra.Tests.Ingestion;

/// <summary>A clock that always shows the same instant.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
