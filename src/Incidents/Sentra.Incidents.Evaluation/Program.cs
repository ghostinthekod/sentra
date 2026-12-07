namespace Sentra.Incidents.Evaluation;

// A named Program class, so it does not clash with other hosts' Program in tests that reference several.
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

        return await new EvaluationRun(Console.Out, Console.In).RunAsync(args, cancellation.Token);
    }
}
