namespace Sentra.Incidents.Evaluation;

/// <summary>What the developer asked the evaluation to do.</summary>
internal sealed record EvaluationCommand(bool ByAgent, bool AgreedAlready, string[] Settings)
{
    public const string Usage =
        "Usage: [--agent] [--yes] [--Incidents:Triage:<setting>=<value>] [--Evaluation:<setting>=<value>]\n"
        + "Without --agent the rules are scored, which calls no model. With it the agent is, after the cost is stated and you agree; --yes agrees in advance.";

    private const string Agent = "--agent";
    private const string Yes = "--yes";

    /// <summary>The command, or nothing when an argument is not understood.</summary>
    public static EvaluationCommand? Parse(string[] args)
    {
        var settings = args.Where(IsSetting).ToArray();
        var flags = args.Except(settings).ToList();
        return flags.All(flag => flag is Agent or Yes)
            ? new EvaluationCommand(flags.Contains(Agent), flags.Contains(Yes), settings)
            : null;
    }

    private static bool IsSetting(string arg) =>
        arg.StartsWith("--Incidents:", StringComparison.Ordinal) || arg.StartsWith("--Evaluation:", StringComparison.Ordinal);
}
