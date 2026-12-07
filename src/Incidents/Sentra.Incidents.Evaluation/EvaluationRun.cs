using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sentra.Incidents.Application;

namespace Sentra.Incidents.Evaluation;

/// <summary>One run of the evaluation command: scores the rules, or the agent once the developer has seen the cost and agreed.</summary>
internal sealed class EvaluationRun(TextWriter output, TextReader input, Action<IServiceCollection>? replaceServices = null)
{
    public async Task<int> RunAsync(string[] args, CancellationToken ct)
    {
        if (EvaluationCommand.Parse(args) is not { } command)
        {
            await output.WriteLineAsync(EvaluationCommand.Usage);
            return 1;
        }

        try
        {
            var cases = LabelledSet.Load();
            await (command.ByAgent ? ByAgentAsync(command, cases, ct) : ScoreAsync(new RuleBasedTriageEngine(), "the rules", cases, ct));
            return 0;
        }
        catch (OptionsValidationException unusable)
        {
            // A setting that cannot work, such as a missing key or price: say which, without a stack trace.
            await output.WriteLineAsync($"The settings cannot be used: {unusable.Message}");
            return 1;
        }
    }

    private async Task ByAgentAsync(EvaluationCommand command, IReadOnlyList<EvaluationCase> cases, CancellationToken ct)
    {
        await using var services = AgentSetup.Build(command.Settings, new CaseHistories(cases), replaceServices);
        await output.WriteLineAsync(Notice(services, cases.Count));
        if (command.AgreedAlready || await AgreesAsync(ct))
        {
            await ScoreAsync(AgentSetup.Engine(services), "the agent", cases, ct);
        }
        else
        {
            await output.WriteLineAsync("Nothing was sent.");
        }
    }

    private async Task ScoreAsync(ITriageEngine engine, string judge, IReadOnlyList<EvaluationCase> cases, CancellationToken ct)
    {
        await output.WriteLineAsync($"Triage evaluation: {cases.Count} incidents, judged by {judge}");
        var report = await new TriageEvaluator(engine).EvaluateAsync(cases, ct);
        report.WriteTo(output);
    }

    private async Task<bool> AgreesAsync(CancellationToken ct)
    {
        await output.WriteAsync("Continue? [y/N] ");
        var answer = await input.ReadLineAsync(ct);
        await output.WriteLineAsync();
        return string.Equals(answer?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
    }

    private static string Notice(IServiceProvider services, int incidents) =>
        CostNotice.For(
            services.GetRequiredService<IChatClient>().GetService<ChatClientMetadata>(),
            incidents,
            services.GetRequiredService<IOptions<IncidentTriageOptions>>().Value.MaxLookups,
            services.GetRequiredService<IOptions<EvaluationOptions>>().Value);
}
