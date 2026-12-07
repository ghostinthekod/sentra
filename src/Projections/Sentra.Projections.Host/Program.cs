using Sentra.Projections.Host;
using Sentra.Projections.Persistence;
using Sentra.ServiceDefaults;

await using var host = ProjectionWorker.Build(args);
await host.MigrateOneAtATimeAsync(host.MigrateProjectionsDatabaseAsync, host.Lifetime.ApplicationStopping);
await host.RunAsync();
