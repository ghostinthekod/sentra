using Sentra.Response.Application;
using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Persistence;

/// <summary>Adds entries to the same unit of work as the response action, so a step and its entry are stored together.</summary>
internal sealed class AuditLog(ResponseDbContext db) : IAuditLog
{
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);
}
