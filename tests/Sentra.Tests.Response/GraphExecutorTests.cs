using System.Net;
using Azure.Core;
using Microsoft.Extensions.Options;
using Sentra.Response.Application;
using Sentra.Response.Domain;
using Sentra.Response.Infrastructure.Execution;

namespace Sentra.Tests.Response;

/// <summary>Ticket 29, ADR 0025: "disable user" carried out through Microsoft Graph, against a fake Graph.</summary>
public sealed class GraphExecutorTests : IDisposable
{
    private const string Alice = "alice@contoso-test.example";
    private const string GraphTenant = "tenant-graph";

    private readonly RecordingGraph _graph = new();

    [Fact]
    public async Task An_allowed_user_is_disabled_through_graph_and_graphs_answer_is_reported()
    {
        _graph.Answer(HttpStatusCode.NoContent, requestId: "request-17");

        var answer = await Executor(allowedUsers: [Alice]).ExecuteAsync(DisableUser(Alice), TestContext.Current.CancellationToken);

        var sent = Assert.Single(_graph.Sent);
        Assert.Equal(HttpMethod.Patch, sent.Method);
        Assert.Equal("https://graph.test/v1.0/users/alice%40contoso-test.example", sent.Uri);
        Assert.Equal("""{"accountEnabled":false}""", sent.Body);
        Assert.Null(answer.Failure);
        Assert.Equal("Microsoft Graph disabled the account: 204 No Content, request-id request-17.", answer.Report);
    }

    [Fact]
    public async Task A_user_who_is_not_allowed_is_not_touched()
    {
        var answer = await Executor(allowedUsers: [Alice]).ExecuteAsync(
            DisableUser("ceo@contoso-test.example"), TestContext.Current.CancellationToken);

        Assert.Empty(_graph.Sent);
        Assert.Equal(
            "ceo@contoso-test.example is not among the users the Graph executor may disable (Response:Graph:AllowedUsers).",
            answer.Failure);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "Microsoft Graph knows no user alice@contoso-test.example: 404 Not Found.")]
    [InlineData(HttpStatusCode.Forbidden, "Microsoft Graph refused to disable alice@contoso-test.example: 403 Forbidden. The application needs the User.EnableDisableAccount.All permission.")]
    [InlineData(HttpStatusCode.Unauthorized, "Microsoft Graph did not accept the worker's token: 401 Unauthorized. Check the Response:Graph credentials.")]
    [InlineData(HttpStatusCode.BadRequest, "Microsoft Graph could not disable alice@contoso-test.example: 400 Bad Request.")]
    public async Task A_user_graph_does_not_know_or_will_not_disable_is_an_answer_not_an_error(HttpStatusCode status, string failure)
    {
        _graph.Answer(status);

        var answer = await Executor(allowedUsers: [Alice]).ExecuteAsync(DisableUser(Alice), TestContext.Current.CancellationToken);

        Assert.Equal(failure, answer.Failure);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_graph_that_is_busy_or_down_leaves_the_answer_unknown(HttpStatusCode status)
    {
        _graph.Answer(status);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => Executor(allowedUsers: [Alice]).ExecuteAsync(DisableUser(Alice), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_answer_without_a_request_id_is_reported_as_such()
    {
        _graph.Answer(HttpStatusCode.NoContent);

        var answer = await Executor(allowedUsers: [Alice]).ExecuteAsync(DisableUser(Alice), TestContext.Current.CancellationToken);

        Assert.Equal("Microsoft Graph disabled the account: 204 No Content, request-id none.", answer.Report);
    }

    [Fact]
    public async Task An_action_of_a_tenant_whose_environment_is_not_the_configured_directory_is_not_carried_out()
    {
        var answer = await Executor(allowedUsers: [Alice]).ExecuteAsync(
            DisableUser(Alice, tenant: "tenant-elsewhere"), TestContext.Current.CancellationToken);

        Assert.Empty(_graph.Sent);
        Assert.Equal(
            "The Graph executor's directory is the environment of tenant tenant-graph, not of tenant tenant-elsewhere (Response:Graph:Tenant).",
            answer.Failure);
    }

    [Fact]
    public async Task Isolating_a_device_is_not_the_graph_executors_job()
    {
        var policy = new GuardrailPolicy(new TenantId(GraphTenant), GuardrailRule.Approve, GuardrailRule.Approve, []);
        var isolate = ResponseAction.Request(
            new ResponseActionId(Guid.CreateVersion7()), new IncidentId(Guid.CreateVersion7()), new Entity(EntityKind.Device, "laptop-17"),
            policy, DateTimeOffset.UnixEpoch);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Executor(allowedUsers: [Alice]).ExecuteAsync(isolate, TestContext.Current.CancellationToken));
        Assert.Empty(_graph.Sent);
    }

    [Fact]
    public async Task Each_request_to_graph_carries_a_token_for_graph()
    {
        var credential = new FixedCredential("graph-token");
        using var client = new HttpClient(new GraphToken(credential) { InnerHandler = _graph }) { BaseAddress = new Uri("https://graph.test/v1.0/") };
        _graph.Answer(HttpStatusCode.NoContent);

        await new GraphExecutor(client, Options([Alice])).ExecuteAsync(DisableUser(Alice), TestContext.Current.CancellationToken);

        Assert.Equal("Bearer graph-token", Assert.Single(_graph.Sent).Authorization);
        Assert.Equal(["https://graph.microsoft.com/.default"], credential.AskedScopes);
    }

    public void Dispose() => _graph.Dispose();

    private GraphExecutor Executor(string[] allowedUsers) =>
        new(new HttpClient(_graph, disposeHandler: false) { BaseAddress = new Uri("https://graph.test/v1.0/") }, Options(allowedUsers));

    private static IOptions<GraphOptions> Options(string[] allowedUsers) =>
        Microsoft.Extensions.Options.Options.Create(new GraphOptions { Tenant = GraphTenant, AllowedUsers = allowedUsers });

    private static ResponseAction DisableUser(string user, string tenant = GraphTenant)
    {
        var policy = new GuardrailPolicy(new TenantId(tenant), GuardrailRule.Approve, GuardrailRule.Approve, []);
        return ResponseAction.Request(
            new ResponseActionId(Guid.CreateVersion7()), new IncidentId(Guid.CreateVersion7()), new Entity(EntityKind.User, user), policy,
            DateTimeOffset.UnixEpoch);
    }

    /// <summary>Stands in for Microsoft Graph: records each request and gives the answer the test staged.</summary>
    private sealed class RecordingGraph : HttpMessageHandler
    {
        private HttpStatusCode _status = HttpStatusCode.NoContent;
        private string? _requestId;

        public List<(HttpMethod Method, string Uri, string? Body, string? Authorization)> Sent { get; } = [];

        public void Answer(HttpStatusCode status, string? requestId = null) => (_status, _requestId) = (status, requestId);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Sent.Add((request.Method, request.RequestUri!.AbsoluteUri, body, request.Headers.Authorization?.ToString()));
            var response = new HttpResponseMessage(_status);
            if (_requestId is not null)
            {
                response.Headers.Add("request-id", _requestId);
            }

            return response;
        }
    }

    private sealed class FixedCredential(string token) : TokenCredential
    {
        public List<string> AskedScopes { get; } = [];

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            AskedScopes.AddRange(requestContext.Scopes);
            return new AccessToken(token, DateTimeOffset.UtcNow.AddHours(1));
        }

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(GetToken(requestContext, cancellationToken));
    }
}
