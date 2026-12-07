namespace Sentra.Simulator;

// A named Program class, so it does not clash with the Ingestion API's Program in tests that reference both.
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, pressed) =>
        {
            pressed.Cancel = true;
            cancellation.Cancel();
        };
        using var connection = new SocketsHttpHandler();

        return await new SimulatorRun(connection, TimeProvider.System, Console.Out, Console.Error)
            .RunAsync(args, cancellation.Token);
    }
}
