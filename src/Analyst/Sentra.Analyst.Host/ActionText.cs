using Sentra.Analyst.Domain;
using Sentra.Contracts;

namespace Sentra.Analyst.Host;

/// <summary>The kind of a response action as the API's callers read it: the same words the messages carry.</summary>
internal static class ActionText
{
    public static string Of(ResponseActionKind kind) => kind switch
    {
        ResponseActionKind.IsolateDevice => ResponseActions.IsolateDevice,
        ResponseActionKind.DisableUser => ResponseActions.DisableUser,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A response action without a name."),
    };
}
