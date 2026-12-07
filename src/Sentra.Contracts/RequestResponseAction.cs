using Wolverine.Attributes;

namespace Sentra.Contracts;

/// <summary>
/// A command to the Response module: answer this incident's entity with a response action. Sent once per incident,
/// on its first malicious verdict, with the confidence and reasons of that verdict.
/// Which action, and whether it may run, is the Response module's to decide.
/// Published on <see cref="Topics.Responses"/>.
/// </summary>
[MessageIdentity("sentra.request-response-action")]
public sealed record RequestResponseAction(
    TenantId TenantId,
    Guid IncidentId,
    string EntityKind,
    string EntityId,
    double Confidence,
    IReadOnlyList<string> Reasons,
    DateTimeOffset RequestedAt);
