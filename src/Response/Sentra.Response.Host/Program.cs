using Microsoft.Extensions.Hosting;
using Sentra.Response.Host;
using Sentra.Response.Infrastructure.Persistence;
using Sentra.ServiceDefaults;

using var host = ResponseWorker.Build(args);
await host.MigrateOneAtATimeAsync(host.MigrateResponseDatabaseAsync, host.Lifetime.ApplicationStopping);
await host.RunAsync();
