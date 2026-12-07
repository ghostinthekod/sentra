using System.Text.Json.Serialization;
using System.Text.Json;
using Sentra.Ingestion.Alerts;
using Sentra.Ingestion.Messaging;
using Sentra.Ingestion.Persistence;
using Sentra.KafkaSignIn;
using Sentra.ServiceDefaults;
using Wolverine.EntityFrameworkCore;
using Wolverine;

var builder = WebApplication.CreateBuilder(args);
builder.AddSentraTelemetry();
builder.AddSentraHealthChecks();
builder.AddSentraSignIn();

var database = builder.Configuration.GetConnectionString("sentra")
    ?? throw new InvalidOperationException("Connection string 'sentra' is not configured.");
var kafka = builder.Configuration.GetConnectionString("kafka")
    ?? throw new InvalidOperationException("Connection string 'kafka' is not configured.");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddSentraApiDescription();
builder.Services.ConfigureHttpJsonOptions(json =>
    json.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddDbContextWithWolverineIntegration<IngestionDbContext>(db => IngestionDbContext.Configure(db, database));
builder.Services.AddScoped<TenantScope>();
builder.Host.UseWolverine(options =>
{
    options.ConfigureIngestionMessaging(database, kafka);

    // ADR 0027: the same module setup talks to the local Kafka container or, signed in, to Event Hubs.
    options.SignInToKafka(builder.Configuration, kafka);
});
builder.Services.AddScoped<ReceiveAlertHandler>();

var app = builder.Build();
app.MapSentraHealthEndpoints();

// ADR 0024: a caller posts only for a tenant its roles name.
app.MapGroup("").RequireAuthorization(SentraPolicies.Tenant).MapAlertEndpoints();
app.MapSentraApiDescription();

await app.MigrateOneAtATimeAsync(app.MigrateIngestionDatabaseAsync, app.Lifetime.ApplicationStopping);
await app.RunAsync();
