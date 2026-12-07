using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Sentra.Simulator;
using DomainTenantId = Sentra.Incidents.Domain.TenantId;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class SignInLookupWorkerTests(PipelineWorkerFixture worker)
{
    private const string Bob = "bob@contoso.example";
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ReadTopicFor = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Impossible_travel_ends_benign_when_the_user_has_signed_in_from_there_before()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.AddSignInAsync("tenant-traveller", Bob, Nine.AddDays(-7), "Nigeria", "Lagos", ct);

        var incident = await ImpossibleTravelTriagedByAgentAsync("tenant-traveller", ct);

        Assert.Equal(("Resolved", "Benign"), (incident.Status, incident.Verdict));
    }

    [Fact]
    public async Task Impossible_travel_ends_suspicious_when_only_another_tenants_user_of_that_name_has_signed_in_from_there()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.AddSignInAsync("tenant-somebody-else", Bob, Nine.AddDays(-7), "Nigeria", "Lagos", ct);

        var incident = await ImpossibleTravelTriagedByAgentAsync("tenant-homebody", ct);

        Assert.Equal(("Open", "Suspicious"), (incident.Status, incident.Verdict));
    }

    [Fact]
    public async Task The_agents_lookup_and_what_it_found_are_stored_with_the_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        await worker.AddSignInAsync("tenant-trail", Bob, Nine.AddDays(-3), "Nigeria", "Lagos", ct);

        var incident = await ImpossibleTravelTriagedByAgentAsync("tenant-trail", ct);

        var (tool, input, result) = Assert.Single(await worker.TrailOfAsync(incident.Id, ct));
        Assert.Equal("GetRecentSignIns", tool);
        Assert.Contains(Bob, input, StringComparison.Ordinal);
        Assert.Contains("Lagos", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_announced_verdict_carries_the_agents_trail_and_stays_far_below_what_a_topic_takes()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var day in Enumerable.Range(1, 25))
        {
            // More sign-ins than a lookup gives back, so the result is as long as it gets.
            await worker.AddSignInAsync("tenant-long-trail", Bob, Nine.AddDays(-day), "Nigeria", $"Lagos, district {day}", ct);
        }

        string announced = string.Empty;
        // Read while the agent's worker runs: a worker that stops may leave the announcement in its outbox for the next one.
        await ImpossibleTravelTriagedByAgentAsync("tenant-long-trail", ct, whileTheWorkerRuns: () => announced =
            worker.RecordsContaining(Topics.Incidents, "sentra.incident-triaged", "tenant-long-trail", ReadTopicFor)[^1].Message.Value);

        var lookup = Assert.Single(JsonSerializer.Deserialize<IncidentTriaged>(announced, JsonSerializerOptions.Web)!.Trail!);
        Assert.Equal("GetRecentSignIns", lookup.Tool);
        Assert.Contains("district 20", lookup.Result, StringComparison.Ordinal);

        // Twenty lookups, the most the settings allow, of this size would still be a small part of Kafka's 1 MB (ADR 0020).
        Assert.InRange(announced.Length, 1, 20_000);
    }

    [Fact]
    public async Task The_history_gives_a_users_latest_sign_ins_before_the_moment_newest_first()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var day in Enumerable.Range(1, 25))
        {
            await worker.AddSignInAsync("tenant-history", Bob, Nine.AddDays(-day), "Switzerland", $"City {day}", ct);
        }

        await worker.AddSignInAsync("tenant-history", Bob, Nine, "Nigeria", "At the moment itself", ct);
        await worker.AddSignInAsync("tenant-history", "alice@contoso.example", Nine.AddDays(-1), "France", "Somebody else", ct);
        await using var scope = worker.CreateWorkerScope();

        var signIns = await scope.ServiceProvider.GetRequiredService<ISignInHistory>()
            .RecentAsync(new DomainTenantId("tenant-history"), Bob, Nine, ct);

        Assert.Equal(Enumerable.Range(1, 20).Select(day => $"City {day}"), signIns.Select(signIn => signIn.City));
        Assert.Equal(new SignIn(Nine.AddDays(-1), "Switzerland", "City 1"), signIns[0]);
    }

    private async Task<StoredIncident> ImpossibleTravelTriagedByAgentAsync(string tenantId, CancellationToken ct, Action? whileTheWorkerRuns = null)
    {
        await worker.StopWorkerAsync(ct);
        try
        {
            using var withAgent = await worker.StartWorkerWithAgentAsync(ScriptedModels.LooksUpSignInsOf(Bob), ct);
            var alerts = ScenarioCatalogue.Find("impossible-travel")!.Alerts;
            foreach (var (alert, index) in alerts.Select((alert, index) => (alert, index)))
            {
                var receivedAt = Nine.AddSeconds(index);
                await worker.PublishAsync(
                    new AlertReceived(
                        new TenantId(tenantId), Guid.CreateVersion7(), alert.SourceAlertId, alert.EntityKind, alert.EntityId,
                        alert.Title, alert.Severity, receivedAt - alert.Age, receivedAt),
                    ct);
            }

            var incident = Assert.Single(await worker.IncidentsOnceAsync(
                tenantId, incidents => incidents.Any(incident => incident.AlertIds.Length == alerts.Count && incident.Verdict is not null), ct));
            whileTheWorkerRuns?.Invoke();
            await withAgent.StopAsync(ct);
            return incident;
        }
        finally
        {
            await worker.StartWorkerAsync(ct);
        }
    }
}
