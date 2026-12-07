namespace Sentra.Response.Infrastructure.Execution;

/// <summary>Which executor carries out a kind of response action (ADR 0025).</summary>
public enum ExecutorChoice
{
    Simulated,
    Graph,
}
