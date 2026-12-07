using Microsoft.Extensions.Hosting;
using Sentra.Incidents.Host;
using Sentra.Incidents.Infrastructure.Persistence;
using Sentra.ServiceDefaults;

using var host = PipelineWorker.Build(args);
await host.MigrateOneAtATimeAsync(host.MigrateIncidentsDatabaseAsync, host.Lifetime.ApplicationStopping);
await host.RunAsync();
