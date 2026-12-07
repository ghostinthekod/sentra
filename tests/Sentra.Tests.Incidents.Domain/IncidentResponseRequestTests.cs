namespace Sentra.Tests.Incidents.Domain;

public sealed class IncidentResponseRequestTests
{
    private static readonly TenantId TenantA = new("tenant-a");
    private static readonly Entity Laptop = new(EntityKind.Device, "laptop-17");
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly Verdict Malicious = new(VerdictKind.Malicious, 0.9, ["Ransomware behaviour"]);

    [Fact]
    public void A_malicious_verdict_requests_a_response_action_and_announces_it()
    {
        var incident = OpenedAtNine();

        incident.TryRecordVerdict(Malicious, [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.Equal(Nine.AddMinutes(1), incident.ResponseRequestedAt);
        Assert.Contains(
            new ResponseActionRequested(incident.Id, incident.TenantId, incident.Entity, Malicious, Nine.AddMinutes(1)), incident.DomainEvents);
    }

    [Fact]
    public void A_verdict_of_a_kind_the_incident_does_not_know_is_refused()
    {
        var incident = OpenedAtNine();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => incident.TryRecordVerdict(new Verdict((VerdictKind)99, 0.7, ["A reason"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1)));
    }

    [Theory]
    [InlineData(VerdictKind.Benign)]
    [InlineData(VerdictKind.Suspicious)]
    public void A_verdict_that_is_not_malicious_requests_no_response_action(VerdictKind kind)
    {
        var incident = OpenedAtNine();

        incident.TryRecordVerdict(new Verdict(kind, 0.7, ["A reason"]), [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));

        Assert.Null(incident.ResponseRequestedAt);
        Assert.DoesNotContain(incident.DomainEvents, raised => raised is ResponseActionRequested);
    }

    [Fact]
    public void A_response_action_is_requested_once_however_often_the_incident_is_called_malicious()
    {
        var incident = OpenedAtNine();
        incident.TryRecordVerdict(Malicious, [], TriageDecider.Agent, alertCount: 1, Nine.AddMinutes(1));
        incident.TryAdd(Alert(Nine.AddMinutes(5)));

        incident.TryRecordVerdict(Malicious, [], TriageDecider.Agent, alertCount: 2, Nine.AddMinutes(6));

        Assert.Equal(Nine.AddMinutes(1), incident.ResponseRequestedAt);
        Assert.Single(incident.DomainEvents, raised => raised is ResponseActionRequested);
    }

    private static Incident OpenedAtNine() => Incident.Open(IncidentId.New(), TenantA, Laptop, Alert(Nine), TimeSpan.FromMinutes(30));

    private static IncidentAlert Alert(DateTimeOffset receivedAt) =>
        new(new AlertId(Guid.CreateVersion7()), "Files encrypted in bulk", Severity.Critical, receivedAt, receivedAt);
}
