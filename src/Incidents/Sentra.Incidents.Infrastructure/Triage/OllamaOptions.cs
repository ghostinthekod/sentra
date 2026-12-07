using System.ComponentModel.DataAnnotations;

namespace Sentra.Incidents.Infrastructure.Triage;

/// <summary>Where the triage agent's model runs. Ollama on this machine asks for no key, so there is none to keep secret.</summary>
internal sealed class OllamaOptions
{
    public const string Section = "Incidents:Triage:Ollama";

    [Required]
    public Uri? Endpoint { get; init; } = new("http://localhost:11434");

    /// <summary>"localhost:11434" without a scheme parses as an address too, and every triage would then fail.</summary>
    public bool HasHttpEndpoint => Endpoint is { IsAbsoluteUri: true } && (Endpoint.Scheme == Uri.UriSchemeHttp || Endpoint.Scheme == Uri.UriSchemeHttps);

    [Required]
    public string Model { get; init; } = "gpt-oss:latest";
}
