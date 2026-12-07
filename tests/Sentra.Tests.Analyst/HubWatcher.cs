using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Sentra.Tests.Shared;

namespace Sentra.Tests.Analyst;

/// <summary>What one connection to a hub was told, in the order it was told.</summary>
internal sealed class HubWatcher<T> : IAsyncDisposable
{
    private readonly ConcurrentQueue<(string Message, T Item)> _told = new();
    private readonly HubConnection _connection;

    private HubWatcher(HubConnection connection, string[] messages)
    {
        _connection = connection;
        foreach (var message in messages)
        {
            connection.On<T>(message, item => _told.Enqueue((message, item)));
        }
    }

    public IReadOnlyList<T> Told => [.. _told.Select(told => told.Item)];

    /// <summary>Connects to the hub as a browser of an analyst of this tenant does, and watches the tenant.</summary>
    public static Task<HubWatcher<T>> WatchAsync(AnalystApi api, string path, string[] messages, string tenantId, CancellationToken ct) =>
        WatchAsync(api, path, messages, [tenantId], tenantId, ct);

    /// <summary>Connects to the hub as a browser of an analyst of these tenants does, and watches one of them.</summary>
    public static async Task<HubWatcher<T>> WatchAsync(
        AnalystApi api, string path, string[] messages, string[] tenantsOfTheAnalyst, string tenantId, CancellationToken ct)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Client.BaseAddress!, path), options =>
            {
                // The in-process server has no WebSockets for a client outside it: long polling goes through its handler.
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => api.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(TestTokens.ForTenants(tenantsOfTheAnalyst));
            })
            .Build();
        var watcher = new HubWatcher<T>(connection, messages);
        await connection.StartAsync(ct);
        await connection.InvokeAsync("WatchTenant", tenantId, ct);
        return watcher;
    }

    public Task WatchTenantAsync(string tenantId, CancellationToken ct) => _connection.InvokeAsync("WatchTenant", tenantId, ct);

    /// <summary>Waits until the connection was told what the test expects, and returns it.</summary>
    public async Task<T> ToldOnceAsync(Func<T, bool> expected, CancellationToken ct) =>
        (await ToldAsOnceAsync((_, item) => expected(item), ct)).Item;

    /// <summary>Waits until the connection was told what the test expects as the message it expects, and returns both.</summary>
    public async Task<(string Message, T Item)> ToldAsOnceAsync(Func<string, T, bool> expected, CancellationToken ct)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            while (true)
            {
                if (_told.FirstOrDefault(told => expected(told.Message, told.Item)) is { Message: not null } told)
                {
                    return told;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), patience.Token);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("The watcher was not told what was expected after a minute.");
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
