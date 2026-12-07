using Microsoft.Extensions.Options;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>
/// Refuses a choice the executors cannot keep: Graph for a device, or Graph without the tenant whose environment its
/// directory is, or with no user it may disable.
/// </summary>
internal sealed class ExecutionOptionsValidation(IOptions<GraphOptions> graph) : IValidateOptions<ExecutionOptions>
{
    public ValidateOptionsResult Validate(string? name, ExecutionOptions options)
    {
        if (options.IsolateDevice == ExecutorChoice.Graph)
        {
            return ValidateOptionsResult.Fail($"Microsoft Graph cannot isolate a device: {ExecutionOptions.Section}:IsolateDevice must be Simulated.");
        }

        return options.DisableUser == ExecutorChoice.Graph ? GraphIsReady(graph.Value) : ValidateOptionsResult.Success;
    }

    private static ValidateOptionsResult GraphIsReady(GraphOptions graph)
    {
        if (string.IsNullOrWhiteSpace(graph.Tenant))
        {
            return ValidateOptionsResult.Fail($"The Graph executor needs {GraphOptions.Section}:Tenant: the tenant whose environment its directory is.");
        }

        return graph.AllowedUsers.Length == 0
            ? ValidateOptionsResult.Fail($"The Graph executor needs {GraphOptions.Section}:AllowedUsers: the test users it may disable.")
            : ValidateOptionsResult.Success;
    }
}
