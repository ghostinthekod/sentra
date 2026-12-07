using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Application;

public sealed class RuleBasedTriageEngine : ITriageEngine
{
    public Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct) =>
        Task.FromResult(new TriageOutcome(TriageRules.Judge(incident), [], TriageDecider.Rules));
}
