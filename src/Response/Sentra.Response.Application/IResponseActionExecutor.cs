using Sentra.Response.Domain;

namespace Sentra.Response.Application;

/// <summary>The executor: what carries out an approved response action in the tenant's environment.</summary>
public interface IResponseActionExecutor
{
    /// <summary>
    /// Carries out the action. The action's id is the key: asked again for an action it has carried out,
    /// the executor changes nothing and answers as it did the first time (ADR 0015).
    /// Not being able to carry it out is an expected outcome and is answered; an exception means the answer is unknown.
    /// </summary>
    Task<ExecutorAnswer> ExecuteAsync(ResponseAction action, CancellationToken ct);
}

/// <summary>What the executor answered: it carried out the action and reports what it did, or it could not and says why.</summary>
public sealed record ExecutorAnswer
{
    private ExecutorAnswer(string? report, string? failure) => (Report, Failure) = (report, failure);

    /// <summary>What the executor did, such as the answer of the tenant's environment. Null when it could not.</summary>
    public string? Report { get; }

    /// <summary>Why the executor could not carry out the action. Null when it did.</summary>
    public string? Failure { get; }

    public static ExecutorAnswer CarriedOut(string report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(report);
        return new ExecutorAnswer(report, failure: null);
    }

    public static ExecutorAnswer Failed(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new ExecutorAnswer(report: null, reason);
    }
}
