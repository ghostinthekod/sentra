using System.ComponentModel.DataAnnotations;

namespace Sentra.Ingestion.Alerts;

/// <summary>The body of an alert post. Public because minimal API validation only covers public types.</summary>
public sealed record PostAlertRequest(
    [Required, StringLength(200)] string SourceAlertId,
    [Required] AlertEntity Entity,
    [Required, StringLength(500)] string Title,
    [Required, AllowedValues("low", "medium", "high", "critical")] string Severity,
    [Required] DateTimeOffset? OccurredAt);

/// <summary>The user or device an alert is about.</summary>
public sealed record AlertEntity(
    [Required, AllowedValues("user", "device")] string Kind,
    [Required, StringLength(200)] string Id);
