using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sentra.Response.Application;
using Sentra.Response.Domain;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>Hands each action to the executor configured for its kind.</summary>
internal sealed class ExecutorByKind(IOptions<ExecutionOptions> execution, IServiceProvider services) : IResponseActionExecutor
{
    public Task<ExecutorAnswer> ExecuteAsync(ResponseAction action, CancellationToken ct) =>
        services.GetRequiredKeyedService<IResponseActionExecutor>(execution.Value.For(action.Kind)).ExecuteAsync(action, ct);
}
