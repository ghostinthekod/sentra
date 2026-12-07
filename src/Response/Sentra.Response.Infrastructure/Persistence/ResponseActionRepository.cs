using Microsoft.EntityFrameworkCore;
using Sentra.Response.Application;
using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Persistence;

internal sealed class ResponseActionRepository(ResponseDbContext db) : IResponseActionRepository
{
    public Task<bool> ExistsForAsync(TenantId tenantId, IncidentId incidentId, CancellationToken ct) =>
        db.Actions.AsNoTracking().AnyAsync(action => action.TenantId == tenantId && action.IncidentId == incidentId, ct);

    public Task<ResponseAction?> FindAsync(TenantId tenantId, ResponseActionId id, CancellationToken ct) =>
        db.Actions.SingleOrDefaultAsync(action => action.TenantId == tenantId && action.Id == id, ct);

    public void Add(ResponseAction action) => db.Actions.Add(action);
}
