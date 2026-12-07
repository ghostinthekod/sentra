using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Contracts;
using Sentra.Projections.Metrics;
using Sentra.Projections.Persistence;

namespace Sentra.Tests.Projections;

/// <summary>ADR 0007: a query that names no tenant still stays inside the tenant the work is for.</summary>
[Collection(ProjectionWorkerTests.Name)]
public sealed class TenantFilterTests(ProjectionWorkerFixture fixture)
{
    [Fact]
    public async Task A_query_that_names_no_tenant_reads_only_the_rows_of_the_tenant_entered()
    {
        var ct = TestContext.Current.CancellationToken;
        var mine = new TenantId($"filter-{Guid.NewGuid():N}");
        var theirs = new TenantId($"filter-{Guid.NewGuid():N}");
        var myIncident = Guid.NewGuid();
        await SaveAsync(IncidentMetrics.For(mine, myIncident), ct);
        await SaveAsync(IncidentMetrics.For(theirs, Guid.NewGuid()), ct);

        await using var scope = fixture.Worker.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantScope>().Enter(mine);
        var db = scope.ServiceProvider.GetRequiredService<ProjectionsDbContext>();
        var read = await db.IncidentMetrics.AsNoTracking()
            .Where(metrics => metrics.TenantId == mine || metrics.TenantId == theirs)
            .Select(metrics => metrics.IncidentId)
            .ToListAsync(ct);

        Assert.Equal([myIncident], read);
    }

    private async Task SaveAsync(IncidentMetrics metrics, CancellationToken ct)
    {
        await using var scope = fixture.Worker.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantScope>().Enter(metrics.TenantId);
        var db = scope.ServiceProvider.GetRequiredService<ProjectionsDbContext>();
        db.IncidentMetrics.Add(metrics);
        await db.SaveChangesAsync(ct);
    }
}
