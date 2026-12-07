using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Evaluation;

/// <summary>
/// Answers the agent's lookups from the labelled incidents, in place of the database. The history belongs to the
/// entity of a labelled incident, so a lookup about anybody else finds nothing, as it would in the worker.
/// </summary>
internal sealed class CaseHistories(IReadOnlyList<EvaluationCase> cases) : ISignInHistory, IIncidentHistory
{
    public Task<IReadOnlyList<SignIn>> RecentAsync(TenantId tenantId, string userId, DateTimeOffset before, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SignIn>>(
            [.. CasesAbout(userId).SelectMany(labelled => labelled.SignIns)
                .Select(signIn => new SignIn(EvaluationCase.Now.AddDays(-signIn.DaysBefore), signIn.Country, signIn.City))]);

    public Task<IReadOnlyList<PastIncident>> EarlierAsync(TenantId tenantId, Entity entity, DateTimeOffset before, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PastIncident>>(
            [.. CasesAbout(entity.Id).SelectMany(labelled => labelled.PastIncidents)
                .Select(past => new PastIncident(EvaluationCase.Now.AddDays(-past.DaysBefore), past.Status, past.Verdict, past.Alerts))]);

    private IEnumerable<EvaluationCase> CasesAbout(string entityId) =>
        cases.Where(labelled => string.Equals(labelled.Entity.Id, entityId, StringComparison.OrdinalIgnoreCase));
}
