using Microsoft.AspNetCore.Http.HttpResults;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Host;

/// <summary>The clear answer an analyst gets when a claim, a close or a decision is refused.</summary>
internal static class Refusals
{
    public static ProblemHttpResult Of(ClaimAnswer refused) => refused.Result switch
    {
        ClaimResult.Closed => Conflict("Escalation already closed", "This escalation is closed and can no longer be claimed."),
        _ => Conflict("Escalation already claimed", $"This escalation is already claimed by {refused.ClaimedBy}."),
    };

    public static ProblemHttpResult Of(CloseResult refused) => refused switch
    {
        CloseResult.AlreadyClosed => Conflict("Escalation already closed", "This escalation is already closed."),
        _ => Conflict("Escalation not claimed by this analyst", "Only the analyst who claimed an escalation can close it. Claim it first."),
    };

    public static ProblemHttpResult Of(DecideAnswer refused) => refused.Result switch
    {
        DecideResult.Expired => Conflict("Response action expired", "This response action expired and can no longer be decided on."),
        _ => Conflict(
            "Response action already decided",
            $"This response action was already {refused.Decision.ToString()!.ToLowerInvariant()} by {refused.DecidedBy}."),
    };

    private static ProblemHttpResult Conflict(string title, string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: title);
}
