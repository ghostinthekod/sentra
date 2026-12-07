using Microsoft.Extensions.Logging;
using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>Has the executor carry out an approved response action and records what it answered (ADR 0015).</summary>
public sealed partial class ExecuteResponseActionHandler(
    ITenantScope tenantScope,
    IResponseActionRepository actions,
    IResponseActionExecutor executor,
    ResponseActionTransitions transitions,
    TimeProvider clock,
    ILogger<ExecuteResponseActionHandler> logger)
{
    public async Task Handle(ExecuteResponseAction command, CancellationToken ct)
    {
        var tenantId = new TenantId(command.TenantId);
        tenantScope.Enter(tenantId);

        // The command is stored in the transaction that stores the approval, so an action it cannot find is a broken invariant.
        var action = await actions.FindAsync(tenantId, new ResponseActionId(command.ActionId), ct)
            ?? throw new InvalidOperationException($"Tenant '{tenantId.Value}' has no response action {command.ActionId} to execute.");

        // An action that does not await execution means the command came again after the executor's answer
        // was recorded, or was never due: nothing happens, and that is no failure.
        if (!action.AwaitsExecution)
        {
            LogPassedOver(command.ActionId, tenantId.Value, action.Status);
            return;
        }

        var answer = await executor.ExecuteAsync(action, ct);
        var result = Record(answer, action, clock.GetUtcNow());
        await transitions.CommitAsync(action, ct);
        LogExecution(command.ActionId, tenantId.Value, result, action.ExecutionAttempts);
    }

    private static ExecutionResult Record(ExecutorAnswer answer, ResponseAction action, DateTimeOffset at) =>
        answer.Failure is { } reason ? action.RecordFailedAttempt(reason, at) : action.RecordExecution(answer.Report!, at);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Execution of response action {ActionId} of tenant {TenantId}: {Result} after {FailedAttempts} failed attempt(s)")]
    private partial void LogExecution(Guid actionId, string tenantId, ExecutionResult result, int failedAttempts);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Response action {ActionId} of tenant {TenantId} is {Status} and not executed")]
    private partial void LogPassedOver(Guid actionId, string tenantId, ResponseActionStatus status);
}
