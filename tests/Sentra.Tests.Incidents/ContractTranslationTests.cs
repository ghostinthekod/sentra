using Sentra.Contracts;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Tests.Incidents;

public sealed class ContractTranslationTests
{
    [Theory]
    [InlineData("user", EntityKind.User)]
    [InlineData("device", EntityKind.Device)]
    public void The_entity_kind_of_an_alert_is_read_as_the_contract_spells_it(string kind, EntityKind expected)
    {
        var entity = AlertAbout(kind).ToEntity();

        Assert.Equal(new Entity(expected, "laptop-17"), entity);
    }

    [Theory]
    [InlineData("User")]
    [InlineData("mailbox")]
    [InlineData("1")]
    [InlineData("")]
    public void An_entity_kind_outside_the_contract_is_refused(string kind)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AlertAbout(kind).ToEntity());
    }

    [Theory]
    [InlineData("low", Severity.Low)]
    [InlineData("medium", Severity.Medium)]
    [InlineData("high", Severity.High)]
    [InlineData("critical", Severity.Critical)]
    public void The_severity_of_an_alert_is_read_as_the_contract_spells_it(string severity, Severity expected)
    {
        var alert = (AlertAbout("device") with { Severity = severity }).ToIncidentAlert();

        Assert.Equal(expected, alert.Severity);
    }

    [Theory]
    [InlineData("High")]
    [InlineData("urgent")]
    [InlineData("2")]
    public void A_severity_outside_the_contract_is_refused(string severity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => (AlertAbout("device") with { Severity = severity }).ToIncidentAlert());
    }

    private static AlertReceived AlertAbout(string entityKind) =>
        new(new Sentra.Contracts.TenantId("tenant-a"), Guid.CreateVersion7(), "source-1", entityKind, "laptop-17",
            "Malware detected", "high", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
}
