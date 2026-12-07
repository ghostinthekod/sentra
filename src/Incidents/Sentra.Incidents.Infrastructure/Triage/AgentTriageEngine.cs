using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Incidents.Infrastructure.Triage;

/// <summary>
/// Triage by an LLM agent on Microsoft Agent Framework (ADR 0004). The model may look up recent sign-ins
/// and past incidents, and answers in the shape of a verdict.
/// </summary>
internal sealed class AgentTriageEngine(
    IChatClient model, ISignInHistory signIns, IIncidentHistory pastIncidents, IOptions<IncidentTriageOptions> options) : ITriageEngine
{
    /// <summary>The source of the spans for the agent's calls to the model and its lookups.</summary>
    public const string ActivitySourceName = "Sentra.Incidents.TriageAgent";

    // Beyond the allowed lookups the model gets one round in which a further lookup is refused.
    // The tool loop then asks it one last time.
    private const int RoundsAfterTheLastLookup = 1;

    private readonly ChatClientAgent _agent = new(
        // Inside the tool loop, so that each call to the model is a span, and the loop finds the source for its lookups' spans.
        // What the model is told and answers stays out: it names a tenant's users.
        new FunctionInvokingChatClient(new OpenTelemetryChatClient(model, sourceName: ActivitySourceName))
        {
            MaximumIterationsPerRequest = options.Value.MaxLookups + RoundsAfterTheLastLookup,

            // A lookup that fails is not reported to the model as a result to reason about: the triage fails, and the rules decide.
            MaximumConsecutiveErrorsPerRequest = 0,
        },
        new ChatClientAgentOptions
        {
            Name = "triage",
            ChatOptions = new ChatOptions { Instructions = TriagePrompt.Instructions },

            // The tool loop above is ours, with our cap, in place of the agent's default one.
            UseProvidedChatClientAsIs = true,
        });

    public async Task<TriageOutcome> JudgeAsync(Incident incident, CancellationToken ct)
    {
        var budget = new LookupBudget(options.Value.MaxLookups);
        AITool[] tools = [new SignInLookup(signIns, incident, budget).AsTool(), new PastIncidentLookup(pastIncidents, incident, budget).AsTool()];
        var run = new ChatClientAgentRunOptions(new ChatOptions { Tools = tools });

        return new TriageOutcome(await VerdictAsync(incident, budget, run, ct), budget.Trail, TriageDecider.Agent);
    }

    private async Task<Verdict> VerdictAsync(Incident incident, LookupBudget budget, ChatClientAgentRunOptions run, CancellationToken ct)
    {
        try
        {
            // No session is kept: each incident is judged on its own, and nothing of one tenant reaches the next request.
            var response = await _agent.RunAsync<TriageAnswer>(TriagePrompt.Describe(incident), options: run, cancellationToken: ct);
            var verdict = response.Result.ToVerdict();
            return budget.WasRefused ? LeftToAnAnalyst() : verdict;
        }
        // Also when the time allowed ran out: the cap wins over the rules. Whoever cancelled decides whether the outcome is still wanted.
        catch (Exception) when (budget.WasRefused)
        {
            return LeftToAnAnalyst();
        }
    }

    // An agent stopped at its cap decides on less than it wanted to know, or not at all: its answer never resolves the incident (ADR 0004).
    private Verdict LeftToAnAnalyst() =>
        Verdict.ForAnAnalyst($"The agent asked for more than the {options.Value.MaxLookups} lookups allowed, so an analyst decides.");
}
