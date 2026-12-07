using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;
using Sentra.Incidents.Infrastructure.Triage;

namespace Sentra.Tests.Incidents;

public sealed class AgentPastIncidentLookupTests
{
    private const string Bob = "bob@contoso.example";

    private readonly RecordedSignInHistory _signIns = new();

    private readonly RecordedIncidentHistory _pastIncidents = new(
        new PastIncident(TestIncidents.Nine.AddDays(-2), IncidentStatus.Open, VerdictKind.Malicious, ["Ransomware note written"]),
        new PastIncident(TestIncidents.Nine.AddDays(-9), IncidentStatus.Open, null, ["Not triaged yet"]));

    [Fact]
    public async Task The_model_is_offered_a_lookup_of_past_incidents_that_takes_no_entity_and_no_tenant()
    {
        var model = ScriptedModels.AnswersAtOnce();

        await Engine(model).JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        var tools = Assert.Single(model.Requests).Options!.Tools!.Cast<AIFunction>().ToList();
        Assert.Equal(["GetPastIncidents", "GetRecentSignIns"], tools.Select(tool => tool.Name).Order());
        var pastIncidents = tools.Single(tool => tool.Name == "GetPastIncidents");
        Assert.Empty(pastIncidents.JsonSchema.GetProperty("properties").EnumerateObject());
    }

    [Fact]
    public async Task A_lookup_reads_the_incidents_of_the_same_entity_and_tenant_that_opened_before_this_one()
    {
        var incident = TestIncidents.WithOneLowAlert();

        await Engine(ScriptedModels.LooksUpPastIncidents()).JudgeAsync(incident, TestContext.Current.CancellationToken);

        Assert.Equal([(incident.TenantId, incident.Entity, incident.OpenedAt)], _pastIncidents.Asked);
    }

    [Fact]
    public async Task The_model_decides_with_the_past_incidents_it_looked_up()
    {
        var engine = Engine(ScriptedModels.LooksUpPastIncidents());

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        // The scripted model calls the incident malicious only when the looked-up history shows a malicious one.
        Assert.Equal(VerdictKind.Malicious, outcome.Verdict.Kind);
    }

    [Fact]
    public async Task The_lookup_and_the_past_incidents_it_found_are_on_the_agents_trail()
    {
        var engine = Engine(ScriptedModels.LooksUpPastIncidents());

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        var call = Assert.Single(outcome.Trail);
        Assert.Equal("GetPastIncidents", call.Tool);
        var found = JsonDocument.Parse(call.Result).RootElement.EnumerateArray().ToList();
        Assert.Equal(("malicious", "open"), (found[0].GetProperty("verdict").GetString(), found[0].GetProperty("status").GetString()));
        Assert.Equal(TestIncidents.Nine.AddDays(-2), found[0].GetProperty("openedAt").GetDateTimeOffset());
        Assert.Equal("Ransomware note written", Assert.Single(found[0].GetProperty("alerts").EnumerateArray()).GetString());

        // An incident nobody has judged yet says so, and does not pass for a harmless one.
        Assert.Equal(JsonValueKind.Null, found[1].GetProperty("verdict").ValueKind);
    }

    [Fact]
    public async Task Lookups_of_past_incidents_and_of_sign_ins_count_towards_one_cap()
    {
        var engine = Engine(ScriptedModels.AlternatesLookups(Bob), maxLookups: 3);

        var outcome = await engine.JudgeAsync(TestIncidents.WithOneLowAlert(), TestContext.Current.CancellationToken);

        Assert.Equal((2, 1), (_pastIncidents.Asked.Count, _signIns.Asked.Count));
        Assert.Equal(
            ["GetPastIncidents", "GetRecentSignIns", "GetPastIncidents", "GetRecentSignIns"], outcome.Trail.Select(call => call.Tool));
        Assert.Contains("No more lookups", outcome.Trail[3].Result, StringComparison.Ordinal);
        Assert.Equal((VerdictKind.Suspicious, 0.0), (outcome.Verdict.Kind, outcome.Verdict.Confidence));
    }

    private AgentTriageEngine Engine(IChatClient model, int maxLookups = 5) =>
        new(model, _signIns, _pastIncidents, Options.Create(new IncidentTriageOptions { MaxLookups = maxLookups }));
}

/// <summary>An incident history that answers every question the same way and remembers what was asked.</summary>
internal sealed class RecordedIncidentHistory(params PastIncident[] incidents) : IIncidentHistory
{
    private readonly List<(TenantId TenantId, Entity Entity, DateTimeOffset Before)> _asked = [];

    public IReadOnlyList<(TenantId TenantId, Entity Entity, DateTimeOffset Before)> Asked => _asked;

    public Task<IReadOnlyList<PastIncident>> EarlierAsync(TenantId tenantId, Entity entity, DateTimeOffset before, CancellationToken ct)
    {
        _asked.Add((tenantId, entity, before));
        return Task.FromResult<IReadOnlyList<PastIncident>>(incidents);
    }
}
