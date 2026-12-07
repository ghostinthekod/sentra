using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Sentra.Tests.EndToEnd;

/// <summary>An HTTP endpoint standing in for a telemetry collector: it records which paths were posted to, and the posted bytes as text.</summary>
internal sealed class RecordingCollector : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentDictionary<string, bool> _paths = new();
    private readonly StringBuilder _bodies = new();
    private readonly Task _recording;

    public RecordingCollector()
    {
        var port = FreePort();
        Address = $"http://localhost:{port}";
        _listener.Prefixes.Add($"{Address}/");
        _listener.Start();
        _recording = RecordAsync();
    }

    public string Address { get; }

    public HashSet<string> Paths => [.. _paths.Keys];

    public string Bodies
    {
        get
        {
            lock (_bodies)
            {
                return _bodies.ToString();
            }
        }
    }

    public void Dispose()
    {
        _listener.Stop();
        _recording.Wait(TimeSpan.FromSeconds(5));
        _listener.Close();
    }

    private async Task RecordAsync()
    {
        try
        {
            while (_listener.IsListening)
            {
                var context = await _listener.GetContextAsync();
                _paths[context.Request.Url!.AbsolutePath] = true;
                using var body = new StreamReader(context.Request.InputStream, Encoding.Latin1);
                var text = await body.ReadToEndAsync();
                lock (_bodies)
                {
                    _bodies.Append(text);
                }

                context.Response.StatusCode = (int)HttpStatusCode.OK;
                context.Response.Close();
            }
        }
        catch (Exception stopped) when (stopped is HttpListenerException or ObjectDisposedException)
        {
            // The listener was stopped: the test is over.
        }
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
