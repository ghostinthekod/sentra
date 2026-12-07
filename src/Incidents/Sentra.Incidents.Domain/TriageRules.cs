namespace Sentra.Incidents.Domain;

/// <summary>Triage by fixed rules: the most severe alert of the incident decides the verdict.</summary>
public static class TriageRules
{
    public static Verdict Judge(Incident incident)
    {
        var mostSevere = incident.Alerts.Max(alert => alert.Severity);
        var deciding = incident.Alerts.Where(alert => alert.Severity == mostSevere).Select(alert => alert.Title).Distinct();
        var reason = $"Most severe alert is {mostSevere.ToString().ToLowerInvariant()}: {string.Join("; ", deciding)}";

        return mostSevere switch
        {
            Severity.Low => new Verdict(VerdictKind.Benign, 0.8, [reason]),
            Severity.Medium => new Verdict(VerdictKind.Suspicious, 0.6, [reason]),
            _ => new Verdict(VerdictKind.Malicious, 0.9, [reason]),
        };
    }
}
