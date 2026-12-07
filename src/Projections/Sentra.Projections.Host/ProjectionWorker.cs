using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sentra.KafkaSignIn;
using Sentra.Projections.Messaging;
using Sentra.Projections;
using Sentra.ServiceDefaults;
using Wolverine;

namespace Sentra.Projections.Host;

/// <summary>
/// Composition root of the Projection Worker: the host that builds the read model from the event stream. Its HTTP port
/// answers only the cluster's health probes (ticket 31).
/// </summary>
internal static class ProjectionWorker
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddSentraTelemetry();
        builder.AddSentraHealthChecks();
        var database = ConnectionString(builder.Configuration, "sentra");
        var kafka = ConnectionString(builder.Configuration, "kafka");

        builder.Services.AddOptions<ProjectionsOptions>().BindConfiguration(ProjectionsOptions.Section).ValidateDataAnnotations().ValidateOnStart();

        // Wolverine needs the consumer group while it is configured, before the container can validate the options.
        var options = Validated(builder.Configuration.GetSection(ProjectionsOptions.Section).Get<ProjectionsOptions>() ?? new());

        builder.Services.AddProjections(database);
        builder.UseWolverine(wolverine =>
        {
            wolverine.ConfigureProjectionsMessaging(database, kafka, options.ConsumerGroup);

            // ADR 0027: the same module setup talks to the local Kafka container or, signed in, to Event Hubs.
            wolverine.SignInToKafka(builder.Configuration, kafka);
        });

        var worker = builder.Build();
        worker.MapSentraHealthEndpoints();
        return worker;
    }

    private static ProjectionsOptions Validated(ProjectionsOptions options)
    {
        var result = new DataAnnotationValidateOptions<ProjectionsOptions>(Options.DefaultName).Validate(Options.DefaultName, options);
        return result.Failed ? throw new OptionsValidationException(Options.DefaultName, typeof(ProjectionsOptions), result.Failures) : options;
    }

    private static string ConnectionString(IConfiguration configuration, string name) =>
        configuration.GetConnectionString(name)
        ?? throw new InvalidOperationException($"The connection string '{name}' is missing.");
}
