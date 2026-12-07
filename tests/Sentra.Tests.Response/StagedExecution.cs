using System.Collections.Concurrent;
using Sentra.Response.Application;
using Sentra.Response.Domain;

namespace Sentra.Tests.Response;

/// <summary>What a test stages around the worker's executor, per tenant, and how often the worker asked it.</summary>
public sealed class StagedExecution
{
    /// <summary>The reason a staged executor gives for not carrying out an action.</summary>
    public const string Failure = "The device did not answer.";

    private readonly ConcurrentDictionary<string, int> _timesAsked = new();

    private readonly ConcurrentDictionary<string, int> _failuresLeft = new();

    private readonly ConcurrentDictionary<string, bool> _lostAnswers = new();

    private readonly ConcurrentDictionary<string, bool> _unreachable = new();

    private readonly ConcurrentDictionary<string, Func<Guid, Task>> _movesAfter = new();

    /// <summary>The executor reports this many failures for the tenant's actions before it carries one out.</summary>
    public void FailTheNext(string tenantId, int times) => _failuresLeft[tenantId] = times;

    /// <summary>
    /// The executor carries out the tenant's next action and then throws, as when the worker loses the answer
    /// or stops between the executor's call and its own commit.
    /// </summary>
    public void LoseTheNextAnswer(string tenantId) => _lostAnswers[tenantId] = true;

    /// <summary>The executor throws for every action of the tenant and carries out none, as when it cannot be reached.</summary>
    public void MakeUnreachable(string tenantId) => _unreachable[tenantId] = true;

    /// <summary>Runs the move right after the executor carried out the tenant's next action, before the worker saves.</summary>
    public void AfterTheNext(string tenantId, Func<Guid, Task> rivalMove) => _movesAfter[tenantId] = rivalMove;

    /// <summary>How often the worker asked the executor to carry out an action of this tenant.</summary>
    public int TimesAsked(string tenantId) => _timesAsked.GetValueOrDefault(tenantId);

    internal bool CountAndTakeFailure(string tenantId)
    {
        _timesAsked.AddOrUpdate(tenantId, 1, (_, times) => times + 1);
        if (_unreachable.ContainsKey(tenantId))
        {
            throw new InvalidOperationException($"Staged: the executor cannot be reached for {tenantId}.");
        }

        return _failuresLeft.AddOrUpdate(tenantId, -1, (_, left) => left - 1) >= 0;
    }

    internal Task MoveAfterAsync(string tenantId, Guid actionId) =>
        _movesAfter.TryRemove(tenantId, out var move) ? move(actionId) : Task.CompletedTask;

    internal bool TakeLostAnswer(string tenantId) => _lostAnswers.TryRemove(tenantId, out _);
}

internal sealed class StagedExecutor(IResponseActionExecutor inner, StagedExecution staged) : IResponseActionExecutor
{
    public async Task<ExecutorAnswer> ExecuteAsync(ResponseAction action, CancellationToken ct)
    {
        var tenantId = action.TenantId.Value;
        if (staged.CountAndTakeFailure(tenantId))
        {
            return ExecutorAnswer.Failed(StagedExecution.Failure);
        }

        var answer = await inner.ExecuteAsync(action, ct);
        await staged.MoveAfterAsync(tenantId, action.Id.Value);
        return staged.TakeLostAnswer(tenantId)
            ? throw new InvalidOperationException($"Staged: the answer about response action {action.Id.Value} was lost.")
            : answer;
    }
}
