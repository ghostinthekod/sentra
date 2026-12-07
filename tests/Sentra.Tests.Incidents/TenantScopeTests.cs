using Microsoft.EntityFrameworkCore;
using Sentra.Incidents.Infrastructure.Persistence;
using TenantId = Sentra.Incidents.Domain.TenantId;

namespace Sentra.Tests.Incidents;

public sealed class TenantScopeTests
{
    [Fact]
    public void Entering_a_second_tenant_is_refused()
    {
        var scope = new TenantScope();
        scope.Enter(new TenantId("tenant-a"));

        Assert.Throws<InvalidOperationException>(() => scope.Enter(new TenantId("tenant-b")));
        Assert.Equal(new TenantId("tenant-a"), scope.TenantId);
    }

    [Fact]
    public void Entering_the_same_tenant_again_changes_nothing()
    {
        var scope = new TenantScope();
        scope.Enter(new TenantId("tenant-a"));

        scope.Enter(new TenantId("tenant-a"));

        Assert.Equal(new TenantId("tenant-a"), scope.TenantId);
    }

    [Fact]
    public void Every_table_with_a_tenant_has_the_tenant_filter()
    {
        using var db = new IncidentsDbContextFactory().CreateDbContext([]);

        var tenantOwned = db.Model.GetEntityTypes().Where(type => type.FindProperty("TenantId") is not null).ToList();

        Assert.NotEmpty(tenantOwned);
        Assert.All(tenantOwned, type => Assert.NotEmpty(type.GetDeclaredQueryFilters()));
    }
}
