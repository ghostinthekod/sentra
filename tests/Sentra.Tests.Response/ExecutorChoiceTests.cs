using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sentra.Response.Application;
using Sentra.Response.Domain;
using Sentra.Response.Infrastructure.Execution;

namespace Sentra.Tests.Response;

/// <summary>Ticket 29, ADR 0025: configuration chooses the executor for each kind of response action.</summary>
public sealed class ExecutorChoiceTests
{
    [Fact]
    public async Task Without_configuration_every_action_goes_to_the_simulated_executor()
    {
        var (executor, asked) = ExecutorWith([]);

        await executor.ExecuteAsync(Action(EntityKind.User), TestContext.Current.CancellationToken);
        await executor.ExecuteAsync(Action(EntityKind.Device), TestContext.Current.CancellationToken);

        Assert.Equal([ExecutorChoice.Simulated, ExecutorChoice.Simulated], asked);
    }

    [Fact]
    public async Task Disabling_a_user_goes_to_graph_when_configured_and_isolating_a_device_stays_simulated()
    {
        var (executor, asked) = ExecutorWith(new()
        {
            ["Response:Execution:DisableUser"] = "Graph", ["Response:Graph:Tenant"] = "tenant-choice",
            ["Response:Graph:AllowedUsers:0"] = "alice@contoso-test.example",
        });

        await executor.ExecuteAsync(Action(EntityKind.User), TestContext.Current.CancellationToken);
        await executor.ExecuteAsync(Action(EntityKind.Device), TestContext.Current.CancellationToken);

        Assert.Equal([ExecutorChoice.Graph, ExecutorChoice.Simulated], asked);
    }

    [Fact]
    public void Graph_cannot_be_chosen_to_isolate_a_device()
    {
        var refused = Assert.Throws<OptionsValidationException>(() => ExecutionOptionsWith(
            new() { ["Response:Execution:IsolateDevice"] = "Graph", ["Response:Graph:AllowedUsers:0"] = "alice@contoso-test.example" }));

        Assert.Contains("Microsoft Graph cannot isolate a device", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Graph_cannot_be_chosen_without_naming_the_users_it_may_disable()
    {
        var refused = Assert.Throws<OptionsValidationException>(() => ExecutionOptionsWith(
            new() { ["Response:Execution:DisableUser"] = "Graph", ["Response:Graph:Tenant"] = "tenant-choice" }));

        Assert.Contains("Response:Graph:AllowedUsers", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Graph_cannot_be_chosen_without_naming_the_tenant_whose_environment_the_directory_is()
    {
        var refused = Assert.Throws<OptionsValidationException>(() => ExecutionOptionsWith(
            new() { ["Response:Execution:DisableUser"] = "Graph", ["Response:Graph:AllowedUsers:0"] = "alice@contoso-test.example" }));

        Assert.Contains("Response:Graph:Tenant", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("directory-1", null, null)]
    [InlineData(null, null, "a-secret")]
    [InlineData("directory-1", null, "a-secret")]
    [InlineData("directory-1", "", "a-secret")]
    [InlineData("", "client-1", "a-secret")]
    public void A_half_given_app_registration_is_refused(string? directory, string? client, string? secret)
    {
        Assert.Throws<OptionsValidationException>(() => GraphOptionsWith(new()
        {
            ["Response:Graph:DirectoryId"] = directory, ["Response:Graph:ClientId"] = client, ["Response:Graph:ClientSecret"] = secret,
        }));
    }

    [Fact]
    public void With_the_app_registrations_secret_the_worker_signs_in_as_the_app()
    {
        var graph = new GraphOptions { DirectoryId = "directory-1", ClientId = "client-1", ClientSecret = "a-secret" };

        Assert.Equal(new GraphSignIn.AsApp("directory-1", "client-1", "a-secret"), GraphSignIn.From(graph));
        Assert.IsType<Azure.Identity.ClientSecretCredential>(GraphCredentials.For(GraphSignIn.From(graph)));
    }

    [Fact]
    public void With_only_a_client_id_the_worker_signs_in_as_that_user_assigned_identity()
    {
        var graph = new GraphOptions { ClientId = "identity-1" };

        Assert.Equal(new GraphSignIn.AsUserAssignedIdentity("identity-1"), GraphSignIn.From(graph));
        Assert.IsType<Azure.Identity.ManagedIdentityCredential>(GraphCredentials.For(GraphSignIn.From(graph)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Without_a_client_id_the_worker_signs_in_as_its_system_assigned_identity(string? client)
    {
        var graph = new GraphOptions { ClientId = client, DirectoryId = "", ClientSecret = "" };

        Assert.Equal(new GraphSignIn.AsSystemAssignedIdentity(), GraphSignIn.From(graph));
        Assert.IsType<Azure.Identity.ManagedIdentityCredential>(GraphCredentials.For(GraphSignIn.From(graph)));
    }

    [Fact]
    public void The_graph_executors_client_talks_to_the_configured_address_and_its_credential_is_kept_for_graph()
    {
        var provider = Services(new() { ["Response:Graph:BaseAddress"] = "https://graph.test/v1.0/" }).BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(GraphExecutor));

        Assert.Equal(new Uri("https://graph.test/v1.0/"), client.BaseAddress);
        Assert.IsType<Azure.Identity.ManagedIdentityCredential>(
            provider.GetRequiredKeyedService<Azure.Core.TokenCredential>(ExecutorChoice.Graph));
        // Any other Azure client the worker gets later must not sign in as the Graph identity without asking for it.
        Assert.Null(provider.GetService<Azure.Core.TokenCredential>());
    }

    private static GraphOptions GraphOptionsWith(Dictionary<string, string?> settings) =>
        Services(settings).BuildServiceProvider().GetRequiredService<IOptions<GraphOptions>>().Value;

    private static ExecutionOptions ExecutionOptionsWith(Dictionary<string, string?> settings) =>
        Services(settings).BuildServiceProvider().GetRequiredService<IOptions<ExecutionOptions>>().Value;

    private static (IResponseActionExecutor Executor, List<ExecutorChoice> Asked) ExecutorWith(Dictionary<string, string?> settings)
    {
        var asked = new List<ExecutorChoice>();
        var services = Services(settings);
        foreach (var choice in Enum.GetValues<ExecutorChoice>())
        {
            services.AddKeyedScoped<IResponseActionExecutor>(choice, (_, _) => new AskedExecutor(choice, asked));
        }

        return (services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IResponseActionExecutor>(), asked);
    }

    private static ServiceCollection Services(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddResponseExecution(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), database: "Host=nowhere");
        return services;
    }

    private static ResponseAction Action(EntityKind kind)
    {
        var policy = new GuardrailPolicy(new TenantId("tenant-choice"), GuardrailRule.Approve, GuardrailRule.Approve, []);
        return ResponseAction.Request(
            new ResponseActionId(Guid.CreateVersion7()), new IncidentId(Guid.CreateVersion7()), new Entity(kind, "alice@contoso-test.example"),
            policy, DateTimeOffset.UnixEpoch);
    }

    private sealed class AskedExecutor(ExecutorChoice choice, List<ExecutorChoice> asked) : IResponseActionExecutor
    {
        public Task<ExecutorAnswer> ExecuteAsync(ResponseAction action, CancellationToken ct)
        {
            asked.Add(choice);
            return Task.FromResult(ExecutorAnswer.CarriedOut("Asked."));
        }
    }
}
