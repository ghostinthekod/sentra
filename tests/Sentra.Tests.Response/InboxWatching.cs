using Microsoft.Extensions.DependencyInjection;
using Sentra.Response.Application;
using Sentra.Tests.Shared;
using Wolverine;

namespace Sentra.Tests.Response;

/// <summary>Reads the inbox right after each commit of the worker's unit of work.</summary>
internal sealed class InboxWatchingUnitOfWork(IResponseUnitOfWork inner, IMessageContext context, InboxAtCommit inbox) : IResponseUnitOfWork
{
    public async Task CommitAsync(IReadOnlyCollection<OutgoingMessage> messages, CancellationToken ct)
    {
        await inner.CommitAsync(messages, ct);
        await inbox.RecordAsync(context, ct);
    }
}

internal static class InboxWatching
{
    public static void WatchTheInboxAtCommit(this IServiceCollection services, InboxAtCommit inbox)
    {
        var unitOfWork = services.Single(service => service.ServiceType == typeof(IResponseUnitOfWork)).ImplementationType
            ?? throw new InvalidOperationException("IResponseUnitOfWork is expected to be registered by its type, so that it can be wrapped.");
        services.AddScoped(unitOfWork);
        services.AddScoped<IResponseUnitOfWork>(provider => new InboxWatchingUnitOfWork(
            (IResponseUnitOfWork)provider.GetRequiredService(unitOfWork), provider.GetRequiredService<IMessageContext>(), inbox));
    }
}
