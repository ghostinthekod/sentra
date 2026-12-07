namespace Sentra.Tests.Incidents.Domain;

public sealed class TriageRulesTests
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(VerdictKind.Benign, Severity.Low, Severity.Low, Severity.Low)]
    [InlineData(VerdictKind.Suspicious, Severity.Low, Severity.Medium)]
    [InlineData(VerdictKind.Malicious, Severity.Medium, Severity.High, Severity.High)]
    [InlineData(VerdictKind.Malicious, Severity.Low, Severity.Critical)]
    public void The_most_severe_alert_decides_the_verdict(VerdictKind expected, params Severity[] severities)
    {
        var verdict = TriageRules.Judge(IncidentWith(severities));

        Assert.Equal(expected, verdict.Kind);
    }

    [Fact]
    public void The_reasons_name_the_alerts_that_decided()
    {
        var verdict = TriageRules.Judge(IncidentWith(Severity.Low, Severity.High));

        var reason = Assert.Single(verdict.Reasons);
        Assert.Contains("Alert 2", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Alert 1", reason, StringComparison.Ordinal);
    }

    private static Incident IncidentWith(params Severity[] severities)
    {
        var alerts = severities
            .Select((severity, index) => new IncidentAlert(
                new AlertId(Guid.CreateVersion7()), $"Alert {index + 1}", severity, Nine.AddMinutes(index), Nine.AddMinutes(index)))
            .ToList();
        var incident = Incident.Open(
            IncidentId.New(), new TenantId("tenant-a"), new Entity(EntityKind.User, "alice"), alerts[0], TimeSpan.FromMinutes(30));
        foreach (var alert in alerts.Skip(1))
        {
            incident.TryAdd(alert);
        }

        return incident;
    }
}
