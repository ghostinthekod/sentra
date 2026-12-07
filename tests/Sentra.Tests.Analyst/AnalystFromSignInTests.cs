using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Analyst;

/// <summary>
/// Who claimed, closed or decided is the person who signed in, so the audit log names them; a request body can name
/// anyone, and is not believed (ADR 0024's follow-up).
/// </summary>
[Collection(AnalystApiTests.Name)]
public sealed class AnalystFromSignInTests(AnalystApi api)
{
    private const string Alice = "alice@sentra.example";
    private const string Mallory = "mallory@sentra.example";

    [Fact]
    public async Task A_claim_names_the_analyst_who_signed_in_whoever_the_body_names()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-claim-as", "bob@contoso.example", ct);

        using var response = await PostAsync(
            $"/tenants/tenant-claim-as/escalations/{escalation.Id}/claim", TestTokens.ForAnalyst(Alice, "tenant-claim-as"), new { analyst = Mallory }, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(Alice, Assert.Single(await api.OpenEscalationsAsync("tenant-claim-as", ct)).ClaimedBy);
    }

    [Fact]
    public async Task A_decision_names_the_analyst_who_signed_in_whoever_the_body_names()
    {
        var ct = TestContext.Current.CancellationToken;
        var held = await api.AHeldActionAsync("tenant-decide-as", "laptop-17", ct);

        using var response = await PostAsync(
            $"/tenants/tenant-decide-as/response-actions/{held.Id}/approve", TestTokens.ForAnalyst(Alice, "tenant-decide-as"), new { analyst = Mallory }, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(Alice, Assert.Single(await api.DecisionsAsync(held.Id, ct)).DecidedBy);
    }

    [Fact]
    public async Task A_caller_that_is_not_a_person_cannot_claim()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-claim-app", "bob@contoso.example", ct);

        // An application's token has the tenant's role but names no user: there is nobody to record as the analyst.
        using var response = await PostAsync(
            $"/tenants/tenant-claim-app/escalations/{escalation.Id}/claim", TestTokens.ForTenants("tenant-claim-app"), new { analyst = Mallory }, ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(Assert.Single(await api.OpenEscalationsAsync("tenant-claim-app", ct)).ClaimedBy);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string token, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await api.Client.SendAsync(request, ct);
    }
}
