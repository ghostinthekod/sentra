namespace Sentra.Simulator;

/// <summary>A fixed burst of alerts about one user or device, as a real alert source could send it.</summary>
internal sealed record Scenario(string Name, string Description, IReadOnlyList<ScenarioAlert> Alerts);

/// <summary>One alert of a scenario. <paramref name="Age"/> is how long before the run the alert happened.</summary>
internal sealed record ScenarioAlert(
    string SourceAlertId, string EntityKind, string EntityId, string Title, string Severity, TimeSpan Age);
