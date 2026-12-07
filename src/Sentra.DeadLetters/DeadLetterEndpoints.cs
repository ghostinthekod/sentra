using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Sentra.ServiceDefaults;

namespace Sentra.DeadLetters;

/// <summary>A dead letter as a host's operator endpoint gives it.</summary>
public sealed record DeadLetterResponse(Guid Id, string MessageType, string ExceptionType, string Reason, DateTimeOffset SentAt);

/// <summary>
/// The messages this host set aside. They belong to no tenant: a message that cannot be handled may not even name a
/// tenant that can be trusted, and its reason can carry a tenant's data, so only an operator sees them (ADR 0013, 0026).
/// </summary>
public static class DeadLetterEndpoints
{
    /// <summary>Maps the list and the replay, open to the operator role only, whatever group they are mapped on.</summary>
    public static IEndpointRouteBuilder MapDeadLetterEndpoints(this IEndpointRouteBuilder routes)
    {
        var deadLetters = routes.MapGroup("/dead-letters").RequireAuthorization(SentraPolicies.Operator);
        deadLetters.MapGet("/", ListAsync);
        deadLetters.MapPost("/{id:guid}/replay", ReplayAsync);
        return routes;
    }

    private static async Task<Ok<DeadLetterResponse[]>> ListAsync(IDeadLetterBox deadLetters, CancellationToken ct)
    {
        var waiting = await deadLetters.WaitingAsync(ct);
        return TypedResults.Ok(waiting
            .Select(letter => new DeadLetterResponse(letter.Id, letter.MessageType, letter.ExceptionType, letter.Reason, letter.SentAt))
            .ToArray());
    }

    // Accepted, not done: the message is handled again shortly after, and may fail again.
    private static async Task<Results<Accepted, NotFound>> ReplayAsync(Guid id, IDeadLetterBox deadLetters, CancellationToken ct) =>
        await deadLetters.TryReplayAsync(id, ct) ? TypedResults.Accepted((string?)null) : TypedResults.NotFound();
}
