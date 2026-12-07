using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sentra.DeadLetters;
using Sentra.Incidents.Application;
using Sentra.Incidents.Infrastructure.Messaging;
using Sentra.Incidents.Infrastructure;
using Sentra.KafkaSignIn;
using Sentra.ServiceDefaults;
using Wolverine;

namespace Sentra.Incidents.Host;

/// <summary>
/// Composition root of the Pipeline Worker: the host that turns alerts into incidents. Its HTTP port serves only
/// what an operator needs of it, its own dead letters (ADR 0026).
/// </summary>
internal static class PipelineWorker
{
    public static WebApplication Build(string[] args, Action<IServiceCollection>? replaceServices = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddSentraTelemetry();
        builder.AddSentraHealthChecks();
        builder.AddSentraSignIn();
        var database = ConnectionString(builder.Configuration, "sentra");
        var kafka = ConnectionString(builder.Configuration, "kafka");

        builder.Services.AddOptions<IncidentGroupingOptions>()
            .BindConfiguration(IncidentGroupingOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddOptions<IncidentTriageOptions>()
            .BindConfiguration(IncidentTriageOptions.Section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddTriage();
        builder.Services.AddIncidentsInfrastructure(database);
        builder.Services.AddDeadLetterBox();

        // Tests replace the clock or the triage engine here, and collect telemetry.
        replaceServices?.Invoke(builder.Services);
        builder.UseWolverine(options =>
        {
            options.ConfigureIncidentsMessaging(database, kafka);

            // ADR 0027: the same module setup talks to the local Kafka container or, signed in, to Event Hubs.
            options.SignInToKafka(builder.Configuration, kafka);
        });

        var worker = builder.Build();
        worker.MapDeadLetterEndpoints();
        worker.MapSentraHealthEndpoints();
        return worker;
    }

    private static string ConnectionString(IConfiguration configuration, string name) =>
        configuration.GetConnectionString(name)
        ?? throw new InvalidOperationException($"The connection string '{name}' is missing.");
}
