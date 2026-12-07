using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

/// <summary>Judges an incident. Asynchronous, because the LLM agent behind it takes seconds to answer (ADR 0004).</summary>
public interface ITriageEngine
{
    Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct);
}
