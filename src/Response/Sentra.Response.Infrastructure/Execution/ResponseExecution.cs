using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sentra.Response.Application;

namespace Sentra.Response.Infrastructure.Execution;

public static class ResponseExecution
{
    public static IServiceCollection AddResponseExecution(this IServiceCollection services, IConfiguration configuration, string database)
    {
        services.AddOptions<ExecutionOptions>().Bind(configuration.GetSection(ExecutionOptions.Section)).ValidateOnStart();
        services.AddOptions<GraphOptions>().Bind(configuration.GetSection(GraphOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<ExecutionOptions>, ExecutionOptionsValidation>();

        services.AddSingleton(new SimulatedEnvironment(database));
        services.AddKeyedScoped<IResponseActionExecutor, SimulatedExecutor>(ExecutorChoice.Simulated);

        // Keyed, so that no other Azure client of the worker signs in as the Graph identity by accident.
        services.AddKeyedSingleton(
            ExecutorChoice.Graph,
            (provider, _) => GraphCredentials.For(GraphSignIn.From(provider.GetRequiredService<IOptions<GraphOptions>>().Value)));
        services.AddTransient(provider => new GraphToken(provider.GetRequiredKeyedService<Azure.Core.TokenCredential>(ExecutorChoice.Graph)));
        services.AddHttpClient<GraphExecutor>((provider, client) =>
                client.BaseAddress = provider.GetRequiredService<IOptions<GraphOptions>>().Value.BaseAddress)
            .AddHttpMessageHandler<GraphToken>();
        services.AddKeyedScoped<IResponseActionExecutor>(ExecutorChoice.Graph, (provider, _) => provider.GetRequiredService<GraphExecutor>());

        services.AddScoped<IResponseActionExecutor, ExecutorByKind>();
        return services;
    }
}
