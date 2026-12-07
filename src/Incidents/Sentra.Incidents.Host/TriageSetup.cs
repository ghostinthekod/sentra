using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sentra.Incidents.Application;
using Sentra.Incidents.Infrastructure.Triage;

namespace Sentra.Incidents.Host;

internal static class TriageSetup
{
    /// <summary>Registers both triage engines and lets <see cref="IncidentTriageOptions.Engine"/> choose the one handlers get.</summary>
    public static IServiceCollection AddTriage(this IServiceCollection services)
    {
        services.AddKeyedSingleton<ITriageEngine, RuleBasedTriageEngine>(TriageEngineKind.Rules);
        services.AddIncidentsTriageAgent();
        services.AddSingleton<ITriageEngine>(provider => new MeasuredTriageEngine(
            Chosen(provider), provider.GetRequiredService<IMeterFactory>(), provider.GetRequiredService<TimeProvider>()));
        return services;
    }

    private static ITriageEngine Chosen(IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<IncidentTriageOptions>>();
        var rules = services.GetRequiredKeyedService<ITriageEngine>(TriageEngineKind.Rules);
        return options.Value.Engine == TriageEngineKind.Agent
            ? new FallbackTriageEngine(
                services.GetRequiredKeyedService<ITriageEngine>(TriageEngineKind.Agent), rules, options,
                services.GetRequiredService<TimeProvider>(),
                services.GetRequiredService<ILogger<FallbackTriageEngine>>())
            : rules;
    }
}
