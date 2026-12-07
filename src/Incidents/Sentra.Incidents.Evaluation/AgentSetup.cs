using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sentra.Incidents.Application;
using Sentra.Incidents.Infrastructure.Triage;

namespace Sentra.Incidents.Evaluation;

/// <summary>Composes the triage agent as the Pipeline Worker does, with the labelled incidents' histories in place of the database.</summary>
internal static class AgentSetup
{
    public static ServiceProvider Build(string[] settings, CaseHistories histories, Action<IServiceCollection>? replaceServices = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "triage-evaluation.json"))
            .AddUserSecrets(typeof(AgentSetup).Assembly, optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(settings)
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddOptions<IncidentTriageOptions>().BindConfiguration(IncidentTriageOptions.Section).ValidateDataAnnotations();
        services.AddOptions<EvaluationOptions>().BindConfiguration(EvaluationOptions.Section).ValidateDataAnnotations();
        services.AddSingleton<ISignInHistory>(histories);
        services.AddSingleton<IIncidentHistory>(histories);
        services.AddIncidentsTriageAgent();
        replaceServices?.Invoke(services);
        return services.BuildServiceProvider();
    }

    public static ITriageEngine Engine(IServiceProvider services) =>
        new ScoredAgent(
            services.GetRequiredKeyedService<ITriageEngine>(TriageEngineKind.Agent),
            services.GetRequiredService<IOptions<IncidentTriageOptions>>().Value,
            TimeProvider.System);
}
