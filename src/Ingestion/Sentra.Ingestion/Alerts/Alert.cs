using Sentra.Contracts;

namespace Sentra.Ingestion.Alerts;

/// <summary>A single security signal as it was received from a tenant.</summary>
internal sealed class Alert
{
    public required Guid Id { get; init; }

    public required TenantId TenantId { get; init; }

    public required string SourceAlertId { get; init; }

    public required string EntityKind { get; init; }

    public required string EntityId { get; init; }

    public required string Title { get; init; }

    public required string Severity { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required DateTimeOffset ReceivedAt { get; init; }

    public AlertReceived ToAlertReceived() =>
        new(TenantId, Id, SourceAlertId, EntityKind, EntityId, Title, Severity, OccurredAt, ReceivedAt);
}
