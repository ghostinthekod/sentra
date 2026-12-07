using System.Net.Http.Headers;

namespace Sentra.Simulator;

/// <summary>One run of the simulator: reads the command line, sends the scenario, reports what the Ingestion API answered.</summary>
internal sealed class SimulatorRun(HttpMessageHandler connection, TimeProvider clock, TextWriter output, TextWriter error)
{
    private const int Succeeded = 0;
    private const int Failed = 1;

    /// <returns>The exit code of the process.</returns>
    public async Task<int> RunAsync(string[] args, CancellationToken ct)
    {
        var parsed = SimulatorCommand.Parse(args);
        if (parsed.Command is not { } command)
        {
            await error.WriteLineAsync(parsed.Error);
            return Failed;
        }

        try
        {
            await ReportAsync(command, await SendAsync(command, ct), ct);
            return Succeeded;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await error.WriteLineAsync("Cancelled before every alert was sent.");
            return Failed;
        }
        catch (HttpRequestException unreachable)
        {
            // The Aspire host gives the Ingestion API a new port on every start, so a stale --url is an expected mistake.
            await error.WriteLineAsync($"The Ingestion API at {command.IngestionUrl.OriginalString} could not be reached: {unreachable.Message}");
            return Failed;
        }
    }

    private async Task<IReadOnlyList<SentAlert>> SendAsync(SimulatorCommand command, CancellationToken ct)
    {
        using var ingestionApi = new HttpClient(connection, disposeHandler: false) { BaseAddress = command.IngestionUrl };
        if (command.AccessToken is { } token)
        {
            ingestionApi.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await new ScenarioSender(ingestionApi, clock).SendAsync(command.TenantId, command.Scenario, ct);
    }

    private async Task ReportAsync(SimulatorCommand command, IReadOnlyList<SentAlert> sent, CancellationToken ct)
    {
        await output.WriteLineAsync($"{command.Scenario.Name}: {command.Scenario.Description}".AsMemory(), ct);
        foreach (var alert in sent)
        {
            await output.WriteLineAsync($"  {alert.SourceAlertId}: {alert.Outcome}".AsMemory(), ct);
        }
    }
}
