using Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Sentra.Incidents.Application;

namespace Sentra.Incidents.Infrastructure.Triage;

public static class TriageAgentRegistration
{
    /// <summary>
    /// Registers the agent as the triage engine of kind <see cref="TriageEngineKind.Agent"/>,
    /// with the model the settings name as its chat client.
    /// </summary>
    public static IServiceCollection AddIncidentsTriageAgent(this IServiceCollection services)
    {
        services.AddOptions<TriageModelOptions>()
            .BindConfiguration(TriageModelOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<OllamaOptions>()
            .BindConfiguration(OllamaOptions.Section)
            .ValidateDataAnnotations()
            .Validate(ollama => ollama.HasHttpEndpoint, $"{OllamaOptions.Section}:{nameof(OllamaOptions.Endpoint)} must be an absolute http or https address.")
            .ValidateOnStart();
        services.AddOptions<ClaudeOptions>()
            .BindConfiguration(ClaudeOptions.Section)
            .ValidateDataAnnotations()
            .Validate<IOptions<TriageModelOptions>>(
                (claude, model) => model.Value.Provider != TriageModelProvider.Claude || claude.HasApiKey,
                $"{ClaudeOptions.Section}:{nameof(ClaudeOptions.ApiKey)} is required when the provider is Claude.")
            .ValidateOnStart();
        services.AddSingleton(ChatClientOfTheProvider);
        services.AddKeyedSingleton<ITriageEngine, AgentTriageEngine>(TriageEngineKind.Agent);
        return services;
    }

    private static IChatClient ChatClientOfTheProvider(IServiceProvider services) =>
        services.GetRequiredService<IOptions<TriageModelOptions>>().Value.Provider == TriageModelProvider.Claude
            ? Claude(services.GetRequiredService<IOptions<ClaudeOptions>>().Value)
            : Ollama(services.GetRequiredService<IOptions<OllamaOptions>>().Value);

    private static IChatClient Claude(ClaudeOptions claude) =>
        new AnthropicClient { ApiKey = claude.ApiKey }.AsIChatClient(claude.Model, claude.MaxOutputTokens);

    private static OllamaApiClient Ollama(OllamaOptions ollama) => new(ollama.Endpoint!, ollama.Model);
}
