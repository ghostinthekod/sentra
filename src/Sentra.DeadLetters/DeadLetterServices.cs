using Microsoft.Extensions.DependencyInjection;

namespace Sentra.DeadLetters;

public static class DeadLetterServices
{
    /// <summary>Reads and replays the dead letters of this host's own Wolverine message store (ADR 0013, 0026).</summary>
    public static IServiceCollection AddDeadLetterBox(this IServiceCollection services) =>
        services.AddScoped<IDeadLetterBox, WolverineDeadLetterBox>();
}
