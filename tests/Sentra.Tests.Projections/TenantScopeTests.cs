using Sentra.Contracts;
using Sentra.Projections.Persistence;

namespace Sentra.Tests.Projections;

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
    public void Reading_the_tenant_before_one_was_entered_is_a_programming_error()
    {
        var scope = new TenantScope();

        Assert.Throws<InvalidOperationException>(() => scope.TenantId);
    }

    [Fact]
    public void Every_table_with_a_tenant_has_the_tenant_filter()
    {
        using var db = new ProjectionsDbContextFactory().CreateDbContext([]);

        var tenantOwned = db.Model.GetEntityTypes().Where(type => type.FindProperty("TenantId") is not null).ToList();

        Assert.NotEmpty(tenantOwned);
        Assert.All(tenantOwned, type => Assert.NotEmpty(type.GetDeclaredQueryFilters()));
    }
}
