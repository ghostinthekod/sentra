using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>The tenant's audit log. Entries are only added: the port offers nothing that changes or removes one.</summary>
public interface IAuditLog
{
    void Add(AuditEntry entry);
}
