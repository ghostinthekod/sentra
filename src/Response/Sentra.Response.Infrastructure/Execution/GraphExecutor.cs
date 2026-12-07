using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Sentra.Response.Application;
using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>
/// Disables a user through Microsoft Graph by setting <c>accountEnabled</c> to false, which changes nothing when done twice.
/// Graph's answer is the executor's report or its reason; a busy or failing Graph leaves the answer unknown (ADR 0016).
/// </summary>
internal sealed class GraphExecutor(HttpClient graph, IOptions<GraphOptions> options) : IResponseActionExecutor
{
    private const string Permission = "User.EnableDisableAccount.All";

    public async Task<ExecutorAnswer> ExecuteAsync(ResponseAction action, CancellationToken ct)
    {
        if (action.Kind != ResponseActionKind.DisableUser)
        {
            throw new InvalidOperationException($"The Graph executor disables users; it was given {action.Kind}. Check Response:Execution.");
        }

        if (Refusal(action) is { } refusal)
        {
            return ExecutorAnswer.Failed(refusal);
        }

        var user = action.Target.Id;
        using var request = DisableRequest(user);
        using var response = await graph.SendAsync(request, ct);
        return Answer(user, response);
    }

    // The directory is one tenant's environment, and within it only the test users named may be touched.
    private string? Refusal(ResponseAction action)
    {
        var graphOptions = options.Value;
        if (action.TenantId.Value != graphOptions.Tenant)
        {
            return $"The Graph executor's directory is the environment of tenant {graphOptions.Tenant}, "
                + $"not of tenant {action.TenantId.Value} ({GraphOptions.Section}:Tenant).";
        }

        return graphOptions.AllowedUsers.Contains(action.Target.Id, StringComparer.OrdinalIgnoreCase)
            ? null
            : $"{action.Target.Id} is not among the users the Graph executor may disable ({GraphOptions.Section}:AllowedUsers).";
    }

    private static HttpRequestMessage DisableRequest(string user) =>
        new(HttpMethod.Patch, new Uri($"users/{Uri.EscapeDataString(user)}", UriKind.Relative))
        {
            Content = new StringContent("""{"accountEnabled":false}""", Encoding.UTF8, "application/json"),
        };

    private static ExecutorAnswer Answer(string user, HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return ExecutorAnswer.CarriedOut($"Microsoft Graph disabled the account: {Status(response)}, request-id {RequestId(response)}.");
        }

        return LeavesTheAnswerUnknown(response.StatusCode)
            ? throw new HttpRequestException($"Microsoft Graph answered {Status(response)}; whether {user} was disabled is unknown.", null, response.StatusCode)
            : ExecutorAnswer.Failed(Reason(user, response));
    }

    // Graph may still act on a request it timed out, throttled or failed on: retried, never taken as a no.
    private static bool LeavesTheAnswerUnknown(HttpStatusCode status) =>
        status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)status >= 500;

    private static string Reason(string user, HttpResponseMessage response) => response.StatusCode switch
    {
        HttpStatusCode.NotFound => $"Microsoft Graph knows no user {user}: {Status(response)}.",
        HttpStatusCode.Forbidden => $"Microsoft Graph refused to disable {user}: {Status(response)}. The application needs the {Permission} permission.",
        HttpStatusCode.Unauthorized => $"Microsoft Graph did not accept the worker's token: {Status(response)}. Check the {GraphOptions.Section} credentials.",
        _ => $"Microsoft Graph could not disable {user}: {Status(response)}.",
    };

    private static string Status(HttpResponseMessage response) => $"{(int)response.StatusCode} {response.ReasonPhrase ?? response.StatusCode.ToString()}";

    private static string RequestId(HttpResponseMessage response) =>
        response.Headers.TryGetValues("request-id", out var ids) ? ids.First() : "none";
}
