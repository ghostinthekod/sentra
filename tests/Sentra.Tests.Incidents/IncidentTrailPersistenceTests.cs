using Microsoft.Extensions.DependencyInjection;
using Sentra.Incidents.Application;
using Sentra.Incidents.Domain;

namespace Sentra.Tests.Incidents;

[Collection(PipelineWorkerTests.Name)]
public sealed class IncidentTrailPersistenceTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new("tenant-trail-kept");
    private static readonly string[] UsersLookedUp = ["carol", "alice", "bob", "zoe", "dave", "erin", "mallory", "abe"];
    private static readonly Verdict Suspicious = new(VerdictKind.Suspicious, 0.8, ["No earlier sign-in from Nigeria"]);

    [Fact]
    public async Task A_trail_of_several_tool_calls_is_read_back_in_the_order_they_were_made()
    {
        var ct = TestContext.Current.CancellationToken;
        Lookup[] trail = [.. UsersLookedUp.Select(LookupOf)];

        var id = await StoreTriagedAsync(trail, ct);

        Assert.Equal(trail, (await LoadAsync(id, ct)).Trail);
        Assert.Equal(trail.Select(call => call.Input), (await worker.TrailOfAsync(id.Value, ct)).Select(call => call.Input));
    }

    [Fact]
    public async Task A_later_triage_replaces_the_stored_trail_of_the_earlier_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = await StoreTriagedAsync([LookupOf("carol"), LookupOf("alice")], ct);

        await using (var scope = worker.CreateWorkerScope())
        {
            var incident = await FindAsync(scope, id, ct);
            Assert.True(incident.TryAdd(Alert(Nine.AddMinutes(10))));
            Assert.True(incident.TryRecordVerdict(Suspicious, [LookupOf("bob")], TriageDecider.Agent, alertCount: 4, Nine.AddMinutes(2)));
            await scope.ServiceProvider.GetRequiredService<IIncidentsUnitOfWork>().CommitAsync([], ct);
        }

        Assert.Equal([LookupOf("bob")], (await LoadAsync(id, ct)).Trail);
        Assert.Equal(["bob"], (await worker.TrailOfAsync(id.Value, ct)).Select(call => call.Input));
    }

    private async Task<IncidentId> StoreTriagedAsync(Lookup[] trail, CancellationToken ct)
    {
        var incident = Incident.Open(
            IncidentId.New(), Tenant, new Entity(EntityKind.User, $"user-{Guid.NewGuid()}"), Alert(Nine), TimeSpan.FromMinutes(30));

        // Several alerts as well: the trail must come back in order whatever else is loaded with the incident.
        Assert.All([1, 2], minute => Assert.True(incident.TryAdd(Alert(Nine.AddMinutes(minute)))));
        Assert.True(incident.TryRecordVerdict(Suspicious, trail, TriageDecider.Agent, alertCount: 3, Nine.AddMinutes(3)));
        await using var scope = worker.CreateWorkerScope();
        scope.ServiceProvider.GetRequiredService<IIncidentRepository>().Add(incident);
        await scope.ServiceProvider.GetRequiredService<IIncidentsUnitOfWork>().CommitAsync([], ct);
        return incident.Id;
    }

    private async Task<Incident> LoadAsync(IncidentId id, CancellationToken ct)
    {
        await using var scope = worker.CreateWorkerScope();
        return await FindAsync(scope, id, ct);
    }

    private static async Task<Incident> FindAsync(AsyncServiceScope scope, IncidentId id, CancellationToken ct)
    {
        scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(Tenant);
        return (await scope.ServiceProvider.GetRequiredService<IIncidentRepository>().FindAsync(Tenant, id, ct))!;
    }

    private static Lookup LookupOf(string userId) => new("GetRecentSignIns", userId, $"Sign-ins of {userId}");

    private static IncidentAlert Alert(DateTimeOffset receivedAt) =>
        new(new AlertId(Guid.CreateVersion7()), "Sign-in from an unusual country", Severity.Medium, receivedAt, receivedAt);
}
