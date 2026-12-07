using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Sentra.Contracts;
using Sentra.Incidents.Application;
using Sentra.Incidents.Infrastructure.Persistence;

namespace Sentra.Tests.Incidents;

/// <summary>
/// <see cref="IIncidentsUnitOfWork"/> marks the message being handled as handled in the transaction that stores what it
/// changed (ADR 0021), so a crash cannot leave the change stored and the message still waiting to be handled.
/// </summary>
[Collection(PipelineWorkerTests.Name)]
public sealed class InboxTests(PipelineWorkerFixture worker)
{
    private static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_alert_is_marked_handled_in_the_transaction_that_stores_its_incident()
    {
        var ct = TestContext.Current.CancellationToken;
        var alert = new AlertReceived(new TenantId("tenant-inbox"), Guid.CreateVersion7(), $"source-{Guid.NewGuid()}", "user",
            "alice@contoso.example", "Many failed sign-ins", "medium", Nine.AddMinutes(-2), Nine);
        var seen = new ConcurrentQueue<(string BeforeCommit, string AfterCommit, string InboxWrittenBy)>();

        // Only a worker that watches the inbox may receive the alert.
        await worker.StopWorkerAsync(ct);
        try
        {
            using var watching = await worker.StartReplicaAsync(PipelineWorkerFixture.SettleDelay, services =>
            {
                services.AddScoped<IncidentsUnitOfWork>();
                services.AddScoped<IIncidentsUnitOfWork>(provider => new InboxWatchingUnitOfWork(
                    provider.GetRequiredService<IncidentsUnitOfWork>(), worker, alert, seen));
            }, ct);
            try
            {
                await worker.PublishAsync(alert, ct);
                await worker.IncidentsOnceAlertIsHandledAsync("tenant-inbox", alert.AlertId, ct);
                await InboxNoLongerHoldsAsIncomingAsync(alert.AlertId, ct);
            }
            finally
            {
                await watching.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            // The rest of the collection needs the worker, also after this test was cancelled.
            await worker.StartWorkerAsync(CancellationToken.None);
        }

        // The row of the alert in its incident is written once, so its xmin is still the transaction that stored it.
        var storedBy = await worker.TransactionThatStoredAlertAsync(alert.AlertId, ct);
        Assert.Equal(("Incoming", "Handled", storedBy), Assert.Single(seen));
    }

    /// <summary>Waits until the inbox has marked the alert handled, which shows the status read is the alert's.</summary>
    private async Task InboxNoLongerHoldsAsIncomingAsync(Guid alertId, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        while (await worker.InboxStatusOfAsync(alertId, patience.Token) == "Incoming")
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), patience.Token);
        }
    }

    /// <summary>
    /// Reads the alert's inbox status on either side of the commit that opens its incident, and the transaction that
    /// last wrote its inbox row after it. Other commits, such as a triage left scheduled by an earlier test, pass
    /// through unwatched.
    /// </summary>
    private sealed class InboxWatchingUnitOfWork(
        IIncidentsUnitOfWork inner, PipelineWorkerFixture worker, AlertReceived alert, ConcurrentQueue<(string, string, string)> seen)
        : IIncidentsUnitOfWork
    {
        public async Task CommitAsync(IReadOnlyCollection<OutgoingMessage> messages, CancellationToken ct)
        {
            if (!messages.Any(outgoing => outgoing.Message is IncidentOpened opened && opened.FirstAlertId == alert.AlertId))
            {
                await inner.CommitAsync(messages, ct);
                return;
            }

            var beforeCommit = await worker.InboxStatusOfAsync(alert.AlertId, ct);
            await inner.CommitAsync(messages, ct);
            seen.Enqueue((beforeCommit, await worker.InboxStatusOfAsync(alert.AlertId, ct), await worker.InboxTransactionOfAsync(alert.AlertId, ct)));
        }
    }
}
