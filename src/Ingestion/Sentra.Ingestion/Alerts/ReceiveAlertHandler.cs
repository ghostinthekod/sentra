using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sentra.Contracts;
using Sentra.Ingestion.Persistence;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Sentra.Ingestion.Alerts;

/// <summary>Stores an alert received from a tenant and announces it, in one transaction. An alert already known is left alone.</summary>
internal sealed partial class ReceiveAlertHandler(
    TenantScope tenantScope, IDbContextOutbox<IngestionDbContext> outbox, TimeProvider clock, ILogger<ReceiveAlertHandler> logger)
{
    public async Task<AlertReceiptStatus> HandleAsync(TenantId tenantId, PostAlertRequest request, CancellationToken ct)
    {
        tenantScope.Enter(tenantId);
        if (await IsKnownAsync(tenantId, request.SourceAlertId, ct))
        {
            return AlertReceiptStatus.AlreadyReceived;
        }

        var alert = new Alert
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SourceAlertId = request.SourceAlertId,
            EntityKind = request.Entity.Kind,
            EntityId = request.Entity.Id,
            Title = request.Title,
            Severity = request.Severity,
            OccurredAt = request.OccurredAt!.Value,
            ReceivedAt = clock.GetUtcNow(),
        };

        outbox.DbContext.Alerts.Add(alert);
        var key = EntityPartitionKey.For(alert.TenantId, alert.EntityKind, alert.EntityId);
        await outbox.PublishAsync(alert.ToAlertReceived(), new DeliveryOptions { PartitionKey = key });
        try
        {
            await outbox.SaveChangesAndFlushMessagesAsync(ct);
            LogAlertAccepted(alert.Id, tenantId.Value);
            return AlertReceiptStatus.Accepted;
        }
        catch (DbUpdateException exception) when (IsDuplicateAlert(exception))
        {
            return AlertReceiptStatus.AlreadyReceived;
        }
    }

    // The same alert was stored by another request between the check above and this insert.
    private static bool IsDuplicateAlert(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: IngestionDbContext.OneAlertPerSourceIdIndex,
        };

    [LoggerMessage(Level = LogLevel.Information, Message = "Alert {AlertId} of tenant {TenantId} accepted")]
    private partial void LogAlertAccepted(Guid alertId, string tenantId);

    private Task<bool> IsKnownAsync(TenantId tenantId, string sourceAlertId, CancellationToken ct) =>
        outbox.DbContext.Alerts.AsNoTracking()
            .AnyAsync(alert => alert.TenantId == tenantId && alert.SourceAlertId == sourceAlertId, ct);
}
