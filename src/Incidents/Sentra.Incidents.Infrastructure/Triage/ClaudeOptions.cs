using System.ComponentModel.DataAnnotations;

namespace Sentra.Incidents.Infrastructure.Triage;

internal sealed class ClaudeOptions
{
    public const string Section = "Incidents:Triage:Claude";

    /// <summary>A secret: it comes from user secrets or the environment, never from a file in the repository.</summary>
    public string? ApiKey { get; init; }

    [Required]
    public string Model { get; init; } = "claude-haiku-5-5";

    /// <summary>The most the model may write for one request. Its thinking, which Claude does by default, counts too.</summary>
    [Range(1, 128_000)]
    public int MaxOutputTokens { get; init; } = 16_000;

    public bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);
}
