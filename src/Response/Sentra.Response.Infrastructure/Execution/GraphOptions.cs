using System.ComponentModel.DataAnnotations;

namespace Sentra.Response.Infrastructure.Execution;

/// <summary>The Microsoft Graph executor's settings (ADR 0025). Credentials come from user secrets or a managed identity.</summary>
public sealed record GraphOptions : IValidatableObject
{
    public const string Section = "Response:Graph";

    [Required]
    public Uri BaseAddress { get; init; } = new("https://graph.microsoft.com/v1.0/");

    /// <summary>The Sentra tenant whose environment the directory is: actions of any other tenant are not carried out.</summary>
    public string? Tenant { get; init; }

    /// <summary>The only users the executor may disable: this is a learning project with a test directory.</summary>
    public string[] AllowedUsers { get; init; } = [];

    /// <summary>The Entra directory of the app registration, with <see cref="ClientId"/> and <see cref="ClientSecret"/>.</summary>
    public string? DirectoryId { get; init; }

    /// <summary>The app registration's client id, or a user-assigned managed identity's when no secret is set.</summary>
    public string? ClientId { get; init; }

    /// <summary>Set only in user secrets or a Key Vault reference. Without it the executor uses the managed identity.</summary>
    public string? ClientSecret { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var (directory, client, secret) = (GraphSignIn.Given(DirectoryId), GraphSignIn.Given(ClientId), GraphSignIn.Given(ClientSecret));
        if (directory is null != secret is null)
        {
            yield return new ValidationResult(
                $"{Section}:DirectoryId and {Section}:ClientSecret are set together or not at all.", [nameof(DirectoryId), nameof(ClientSecret)]);
        }

        if (secret is not null && client is null)
        {
            yield return new ValidationResult($"{Section}:ClientSecret needs {Section}:ClientId.", [nameof(ClientId)]);
        }
    }
}
