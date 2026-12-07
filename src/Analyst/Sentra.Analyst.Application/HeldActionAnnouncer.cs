using Microsoft.Extensions.Logging;
using Sentra.Analyst.Domain;

namespace Sentra.Analyst.Application;

/// <summary>
/// Tells the people watching a tenant's approvals that a held action changed. Called after the change is stored.
/// The store is the truth and the telling is a courtesy: when it fails, the list is still right for whoever loads it.
/// </summary>
public sealed partial class HeldActionAnnouncer(IHeldActionListeners listeners, ILogger<HeldActionAnnouncer> logger)
{
    public async Task AnnounceAsync(HeldResponseAction held, CancellationToken ct)
    {
        try
        {
            await listeners.TellAsync(held.TenantId, ListedHeldAction.Of(held), ct);
        }
#pragma warning disable CA1031 // Whatever goes wrong while telling browsers must not fail a change that is already stored.
        catch (Exception failure) when (failure is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogNotTold(failure, held.Id.Value, held.TenantId.Value);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nobody was told that held response action {ActionId} of tenant {TenantId} changed")]
    private partial void LogNotTold(Exception failure, Guid actionId, string tenantId);
}
