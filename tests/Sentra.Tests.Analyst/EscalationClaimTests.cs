using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Analyst.Application;
using Sentra.Analyst.Domain;

namespace Sentra.Tests.Analyst;

[Collection(AnalystApiTests.Name)]
public sealed class EscalationClaimTests(AnalystApi api)
{
    private const string Alice = "alice@sentra.example";
    private const string Carol = "carol@sentra.example";

    [Fact]
    public async Task Claiming_sets_the_analyst_on_the_escalation_for_colleagues_to_see()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-claim", "bob@contoso.example", ct);
        Assert.Null(escalation.ClaimedBy);

        using var response = await api.ClaimAsync("tenant-claim", escalation.Id, Alice, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var listed = Assert.Single(await api.OpenEscalationsAsync("tenant-claim", ct));
        Assert.Equal(Alice, listed.ClaimedBy);
    }

    [Fact]
    public async Task A_second_claim_is_refused_with_the_name_of_the_analyst_who_has_the_escalation()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-second-claim", "bob@contoso.example", ct);
        using var first = await api.ClaimAsync("tenant-second-claim", escalation.Id, Alice, ct);

        using var second = await api.ClaimAsync("tenant-second-claim", escalation.Id, Carol, ct);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await second.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        Assert.Contains(Alice, problem!.Detail, StringComparison.Ordinal);
        Assert.Equal(Alice, Assert.Single(await api.OpenEscalationsAsync("tenant-second-claim", ct)).ClaimedBy);
    }

    [Fact]
    public async Task The_analyst_who_has_the_escalation_may_ask_for_it_again()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-claim-again", "bob@contoso.example", ct);
        using var first = await api.ClaimAsync("tenant-claim-again", escalation.Id, Alice, ct);

        using var again = await api.ClaimAsync("tenant-claim-again", escalation.Id, Alice, ct);

        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
    }

    [Fact]
    public async Task Eight_claims_at_the_same_moment_give_exactly_one_winner()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-rush", "bob@contoso.example", ct);
        var analysts = Enumerable.Range(1, 8).Select(number => $"analyst-{number}@sentra.example").ToArray();

        var responses = await Task.WhenAll(analysts.Select(analyst => api.ClaimAsync("tenant-rush", escalation.Id, analyst, ct)));

        var winner = Assert.Single(analysts.Zip(responses), claim => claim.Second.StatusCode == HttpStatusCode.NoContent).First;
        Assert.Equal(7, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(winner, Assert.Single(await api.OpenEscalationsAsync("tenant-rush", ct)).ClaimedBy);
    }

    [Fact]
    public async Task An_analyst_whose_claim_arrives_twice_at_the_same_moment_has_the_escalation_both_times()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-double-click", "bob@contoso.example", ct);
        HttpResponseMessage? first = null;
        api.AfterTheNextReadOf(escalation.Id, async () => first = await api.ClaimAsync("tenant-double-click", escalation.Id, Alice, ct));

        using var second = await api.ClaimAsync("tenant-double-click", escalation.Id, Alice, ct);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (first!.StatusCode, second.StatusCode));
        first.Dispose();
    }

    [Fact]
    public async Task An_analyst_who_loses_a_claim_made_at_the_same_moment_is_told_who_won()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-photo-finish", "bob@contoso.example", ct);
        HttpResponseMessage? alices = null;
        api.AfterTheNextReadOf(escalation.Id, async () => alices = await api.ClaimAsync("tenant-photo-finish", escalation.Id, Alice, ct));

        using var carols = await api.ClaimAsync("tenant-photo-finish", escalation.Id, Carol, ct);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Conflict), (alices!.StatusCode, carols.StatusCode));
        Assert.Contains(Alice, (await carols.Content.ReadFromJsonAsync<ProblemDetails>(ct))!.Detail, StringComparison.Ordinal);
        Assert.Equal("application/problem+json", carols.Content.Headers.ContentType?.MediaType);
        alices.Dispose();
    }

    [Fact]
    public async Task Of_two_analysts_who_both_read_the_escalation_unclaimed_the_second_to_save_is_told_so()
    {
        var ct = TestContext.Current.CancellationToken;
        var listed = await api.AnOpenEscalationAsync("tenant-two-readers", "bob@contoso.example", ct);
        await using var alices = api.Services.CreateAsyncScope();
        await using var carols = api.Services.CreateAsyncScope();
        var alicesCopy = await FindAsync(alices, "tenant-two-readers", listed.Id, ct);
        var carolsCopy = await FindAsync(carols, "tenant-two-readers", listed.Id, ct);
        alicesCopy.Claim(new AnalystId(Alice), DateTimeOffset.UtcNow);
        carolsCopy.Claim(new AnalystId(Carol), DateTimeOffset.UtcNow);

        var aliceSaved = await alices.ServiceProvider.GetRequiredService<IAnalystUnitOfWork>().TryCommitAsync([], ct);
        var carolSaved = await carols.ServiceProvider.GetRequiredService<IAnalystUnitOfWork>().TryCommitAsync([], ct);

        Assert.Equal((true, false), (aliceSaved, carolSaved));
        Assert.Equal(Alice, Assert.Single(await api.OpenEscalationsAsync("tenant-two-readers", ct)).ClaimedBy);
    }

    private static async Task<Escalation> FindAsync(AsyncServiceScope scope, string tenantId, Guid id, CancellationToken ct)
    {
        var tenant = new TenantId(tenantId);
        scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        return (await scope.ServiceProvider.GetRequiredService<IEscalationRepository>().FindAsync(tenant, new EscalationId(id), ct))!;
    }

    [Fact]
    public async Task An_escalation_of_another_tenant_cannot_be_claimed()
    {
        var ct = TestContext.Current.CancellationToken;
        var escalation = await api.AnOpenEscalationAsync("tenant-owner", "bob@contoso.example", ct);

        using var response = await api.ClaimAsync("tenant-stranger", escalation.Id, Alice, ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(Assert.Single(await api.OpenEscalationsAsync("tenant-owner", ct)).ClaimedBy);
    }

    [Fact]
    public async Task An_escalation_that_does_not_exist_cannot_be_claimed()
    {
        using var response = await api.ClaimAsync("tenant-claim", Guid.CreateVersion7(), Alice, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("tenant-claim", " ")]
    [InlineData("%20", Alice)]
    public async Task A_claim_names_a_tenant_and_an_analyst(string tenantId, string analyst)
    {
        using var response = await api.ClaimAsync(tenantId, Guid.CreateVersion7(), analyst, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
