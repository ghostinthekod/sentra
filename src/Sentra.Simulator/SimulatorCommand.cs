namespace Sentra.Simulator;

/// <summary>What the user asked the simulator to do.</summary>
/// <param name="AccessToken">A token for the Ingestion API whose roles name the tenant (ADR 0024); none when the API runs without sign-in.</param>
internal sealed record SimulatorCommand(string TenantId, Scenario Scenario, Uri IngestionUrl, string? AccessToken = null)
{
    public const string Usage =
        "Usage: --tenant <tenant id> --scenario <name> --url <address of the Ingestion API> [--token <access token>]";

    public static ParsedCommand Parse(string[] args)
    {
        var options = ReadOptions(args);
        if (!options.TryGetValue("--tenant", out var tenant))
        {
            return Fail("--tenant is missing.");
        }

        if (!options.TryGetValue("--scenario", out var scenarioName))
        {
            return Fail("--scenario is missing.");
        }

        if (ScenarioCatalogue.Find(scenarioName) is not { } scenario)
        {
            return Fail($"There is no scenario '{scenarioName}'. Scenarios: {ScenarioNames()}.");
        }

        return ReadUrl(options) is { } url
            ? new ParsedCommand(new SimulatorCommand(tenant, scenario, url, options.GetValueOrDefault("--token")), null)
            : Fail("--url is missing or is not an http address.");
    }

    private static Dictionary<string, string> ReadOptions(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index + 1 < args.Length; index += 2)
        {
            options[args[index]] = args[index + 1];
        }

        return options;
    }

    private static Uri? ReadUrl(Dictionary<string, string> options)
    {
        var isHttpAddress = options.TryGetValue("--url", out var text)
            && Uri.TryCreate(text, UriKind.Absolute, out var parsed)
            && parsed.Scheme is "http" or "https";
        return isHttpAddress ? new Uri(text!) : null;
    }

    private static string ScenarioNames() => string.Join(", ", ScenarioCatalogue.All.Select(scenario => scenario.Name));

    private static ParsedCommand Fail(string error) => new(null, $"{error} {Usage}");
}

/// <summary>Either the command, or why the command line could not be understood.</summary>
internal sealed record ParsedCommand(SimulatorCommand? Command, string? Error);
