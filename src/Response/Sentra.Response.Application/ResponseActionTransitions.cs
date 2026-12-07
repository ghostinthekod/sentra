using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>
/// Commits what a response action just went through: the action, an audit entry for each step, and the messages
/// that follow from the steps, in one transaction. Every handler commits through here, so no step misses the audit log.
/// </summary>
public sealed class ResponseActionTransitions(IAuditLog auditLog, IResponseUnitOfWork unitOfWork)
{
    public async Task CommitAsync(ResponseAction action, CancellationToken ct)
    {
        foreach (var entry in action.ToAuditEntries())
        {
            auditLog.Add(entry);
        }

        await unitOfWork.CommitAsync([.. action.ToMessagesForOtherModules(), .. action.ToCommandsForThisModule()], ct);
    }
}
