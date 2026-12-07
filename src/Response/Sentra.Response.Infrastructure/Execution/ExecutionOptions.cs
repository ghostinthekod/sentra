using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>The executor for each kind of response action; every kind is simulated unless configured otherwise.</summary>
public sealed record ExecutionOptions
{
    public const string Section = "Response:Execution";

    public ExecutorChoice DisableUser { get; init; } = ExecutorChoice.Simulated;

    public ExecutorChoice IsolateDevice { get; init; } = ExecutorChoice.Simulated;

    public ExecutorChoice For(ResponseActionKind kind) => kind switch
    {
        ResponseActionKind.DisableUser => DisableUser,
        ResponseActionKind.IsolateDevice => IsolateDevice,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No executor is chosen for this kind of action."),
    };
}
