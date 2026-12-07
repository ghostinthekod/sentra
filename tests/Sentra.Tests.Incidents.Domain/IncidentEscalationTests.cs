namespace Sentra.Tests.Incidents.Domain;

public sealed class IncidentEscalationTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Alice = new(EntityKind.User, "alice@tenant-a.example");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly Verdict Suspicious = new(VerdictKind.Suspicious, 0.6, ["A medium-severity alert"]);

    [Fact]
    public void A_suspicious_verdict_escalates_the_incident_and_announces_it()
    {
        var incident = OpenedAtNine();

        incident.TryRecordVerdict(Suspicious, [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.Equal(Nine.AddMinutes(1), incident.EscalatedAt);
        Assert.Contains(
            new IncidentEscalated(incident.Id, incident.TenantId, incident.Entity, Suspicious, Nine.AddMinutes(1)), incident.DomainEvents);
    }

    [Theory]
    [InlineData(VerdictKind.Benign)]
    [InlineData(VerdictKind.Malicious)]
    public void A_verdict_that_is_not_suspicious_does_not_escalate_the_incident(VerdictKind kind)
    {
        var incident = OpenedAtNine();

        incident.TryRecordVerdict(new Verdict(kind, 0.9, ["A reason"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.Null(incident.EscalatedAt);
        Assert.DoesNotContain(incident.DomainEvents, raised => raised is IncidentEscalated);
    }

    [Fact]
    public void An_incident_is_escalated_once_however_often_it_is_called_suspicious()
    {
        var incident = OpenedAtNine();
        incident.TryRecordVerdict(Suspicious, [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));
        incident.TryAdd(Alert(Nine.AddMinutes(5)));

        incident.TryRecordVerdict(Suspicious, [], TriageDecider.Agent, alertCount: 2, Nine.AddMinutes(6));

        Assert.Equal(Nine.AddMinutes(1), incident.EscalatedAt);
        Assert.Single(incident.DomainEvents, raised => raised is IncidentEscalated);
    }

    private static Incident OpenedAtNine() => Incident.Open(IncidentId.New(), TenantA, Alice, Alert(Nine), TimeSpan.FromMinutes(30));

    private static IncidentAlert Alert(DateTimeOffset receivedAt) =>
        new(new AlertId(Guid.CreateVersion7()), "Sign-in from an unusual country", Severity.Medium, receivedAt, receivedAt);
}
