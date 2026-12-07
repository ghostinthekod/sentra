using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sentra.DeadLetters;
using Sentra.KafkaSignIn;
using Sentra.Response.Application;
using Sentra.Response.Infrastructure.Messaging;
using Sentra.Response.Infrastructure;
using Sentra.ServiceDefaults;
using Wolverine;

namespace Sentra.Response.Host;

/// <summary>
/// Composition root of the Response Worker: the host that decides on response actions. Its HTTP port serves only
/// what an operator needs of it, its own dead letters (ADR 0026).
/// </summary>
internal static class ResponseWorker
{
    public static WebApplication Build(string[] args, Action<IServiceCollection>? replaceServices = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddSentraTelemetry();
        builder.AddSentraHealthChecks();
        builder.AddSentraSignIn();
        var database = ConnectionString(builder.Configuration, "sentra");
        var kafka = ConnectionString(builder.Configuration, "kafka");

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddResponseInfrastructure(database, builder.Configuration);
        builder.Services.AddScoped<ResponseActionTransitions>();
        builder.Services.AddDeadLetterBox();

        // Tests replace the clock here.
        replaceServices?.Invoke(builder.Services);
        builder.UseWolverine(options =>
        {
            options.ConfigureResponseMessaging(database, kafka);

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
