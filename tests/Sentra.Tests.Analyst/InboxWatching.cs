using Microsoft.Extensions.DependencyInjection;
using Sentra.Analyst.Application;
using Sentra.Tests.Shared;
using Wolverine;

namespace Sentra.Tests.Analyst;

/// <summary>Reads the inbox right after each commit of the API's unit of work.</summary>
internal sealed class InboxWatchingUnitOfWork(IAnalystUnitOfWork inner, IMessageContext context, InboxAtCommit inbox) : IAnalystUnitOfWork
{
    public async Task CommitAsync(CancellationToken ct)
    {
        await inner.CommitAsync(ct);
        await inbox.RecordAsync(context, ct);
    }

    public async Task<bool> TryCommitAsync(IReadOnlyCollection<OutgoingMessage> messages, CancellationToken ct)
    {
        var committed = await inner.TryCommitAsync(messages, ct);
        await inbox.RecordAsync(context, ct);
        return committed;
    }
}

internal static class InboxWatching
{
    public static void WatchTheInboxAtCommit(this IServiceCollection services, InboxAtCommit inbox)
    {
        var unitOfWork = services.Single(service => service.ServiceType == typeof(IAnalystUnitOfWork)).ImplementationType
            ?? throw new InvalidOperationException("IAnalystUnitOfWork is expected to be registered by its type, so that it can be wrapped.");
        services.AddScoped(unitOfWork);
        services.AddScoped<IAnalystUnitOfWork>(provider => new InboxWatchingUnitOfWork(
            (IAnalystUnitOfWork)provider.GetRequiredService(unitOfWork), provider.GetRequiredService<IMessageContext>(), inbox));
    }
}
