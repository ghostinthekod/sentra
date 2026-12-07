using Microsoft.Extensions.DependencyInjection.Extensions;
using Sentra.Analyst.Application;
using Sentra.Analyst.Host;
using Sentra.Analyst.Infrastructure.Messaging;
using Sentra.Analyst.Infrastructure.Persistence;
using Sentra.Analyst.Infrastructure;
using Sentra.DeadLetters;
using Sentra.KafkaSignIn;
using Sentra.Projections.Metrics;
using Sentra.Projections.Persistence;
using Sentra.Projections;
using Sentra.ServiceDefaults;
using Wolverine;

var builder = WebApplication.CreateBuilder(args);
builder.AddSentraTelemetry();
builder.AddSentraHealthChecks();
builder.AddSentraSignIn();

var database = builder.Configuration.GetConnectionString("sentra")
    ?? throw new InvalidOperationException("Connection string 'sentra' is not configured.");
var kafka = builder.Configuration.GetConnectionString("kafka")
    ?? throw new InvalidOperationException("Connection string 'kafka' is not configured.");

builder.Services.AddProblemDetails();
builder.Services.AddSentraApiDescription();
builder.Services.AddAnalystInfrastructure(database);
builder.Services.AddDeadLetterBox();

// ADR 0022: the Projections module's read side, so the web app finds the tenant's numbers on this API too.
builder.Services.AddProjections(database);
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<ClaimEscalationUseCase>();
builder.Services.AddScoped<CloseEscalationUseCase>();
builder.Services.AddScoped<DecideApprovalUseCase>();
builder.Services.AddScoped<IncidentListAnnouncer>();
builder.Services.AddScoped<HeldActionAnnouncer>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<IIncidentListeners, SignalRIncidentListeners>();
builder.Services.AddSingleton<IHeldActionListeners, SignalRHeldActionListeners>();
builder.Host.UseWolverine(options =>
{
    options.ConfigureAnalystMessaging(database, kafka);

    // ADR 0027: the same module setup talks to the local Kafka container or, signed in, to Event Hubs.
    options.SignInToKafka(builder.Configuration, kafka);
});

var app = builder.Build();

// ADR 0024: every route of a tenant answers only a caller whose roles name that tenant.
var tenants = app.MapGroup("").RequireAuthorization(SentraPolicies.Tenant);
tenants.MapEscalationEndpoints();
tenants.MapEscalationWorkEndpoints();
tenants.MapApprovalEndpoints();
tenants.MapApprovalDecisionEndpoints();
tenants.MapIncidentEndpoints();
tenants.MapTenantMetricsEndpoints();
app.MapDeadLetterEndpoints();
app.MapSentraHealthEndpoints();
app.MapSentraApiDescription();

// The tenant of a hub connection is not in its route: the hub checks it when the browser picks the tenant to watch.
// A connection closes when its token runs out, so a role taken away stops the live changes at the latest then.
app.MapHub<IncidentsHub>(IncidentsHub.Path, hub => hub.CloseOnAuthenticationExpiration = true).RequireAuthorization(SentraPolicies.SignedIn);
app.MapHub<ApprovalsHub>(ApprovalsHub.Path, hub => hub.CloseOnAuthenticationExpiration = true).RequireAuthorization(SentraPolicies.SignedIn);

await app.MigrateOneAtATimeAsync(
    async ct =>
    {
        await app.MigrateAnalystDatabaseAsync(ct);
        await app.MigrateProjectionsDatabaseAsync(ct);
    },
    app.Lifetime.ApplicationStopping);
await app.RunAsync();
