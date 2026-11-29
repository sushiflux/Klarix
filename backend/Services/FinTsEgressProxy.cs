using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Klarix.Api.Security;

namespace Klarix.Api.Services;

// Connect-time SSRF guard for FinTS. libfintx (1.4.0 and 1.5.0) sends every FinTS message with its own
// HttpWebRequest (FinTSMessage.SendAsync: WebRequest.Create(ConnectionDetails.Url)) and offers no
// way to hand in an HttpClient, a handler or a ConnectCallback. An HttpWebRequest does use
// WebRequest.DefaultWebProxy, so FinTsEgressInstaller sets this in-process proxy there: it listens
// on loopback only (random port), accepts nothing but CONNECT, resolves the target itself, checks
// every address with FinTsAddressGuard and connects only to an address it has just checked. A DNS
// answer that changes between the check before the sync and the connection (DNS rebinding)
// therefore cannot reach an internal address. TLS stays end to end between libfintx and the bank:
// the proxy only relays the encrypted bytes, the certificate check is unchanged.
//
// A refused or failed tunnel reaches libfintx only as "proxy tunnel failed". The real cause is
// recorded per target (host:port) and picked up by BankSyncService through TakeFailure, so the
// user still sees bank.url_not_allowed / bank.unreachable / bank.timeout instead of a generic error.
public sealed class FinTsEgressProxy : IWebProxy, IAsyncDisposable
{
    private const int MaxHeadBytes = 8 * 1024;
    private static readonly TimeSpan HeadTimeout     = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectTimeout  = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaxTunnelLength = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FailureMemory   = TimeSpan.FromMinutes(2);

    private readonly FinTsAddressGuard _guard;
    private readonly ILogger _logger;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, (Exception Error, DateTime At)> _failures = new(StringComparer.OrdinalIgnoreCase);
    private Task? _acceptLoop;

    public FinTsEgressProxy(FinTsAddressGuard guard, ILogger<FinTsEgressProxy> logger)
    {
        _guard  = guard;
        _logger = logger;
    }

    public Uri? Address { get; private set; }
    public bool IsRunning => _acceptLoop is not null;

    public void Start()
    {
        if (_acceptLoop is not null) return;
        _listener.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    // IWebProxy: every FinTS request goes through the proxy, nothing bypasses it.
    public ICredentials? Credentials { get; set; }
    public Uri? GetProxy(Uri destination) => Address ?? throw new InvalidOperationException("FinTS-Proxy läuft nicht.");
    public bool IsBypassed(Uri host) => false;

    // The recorded cause of the last refused or failed tunnel to this target, removed on read.
    public Exception? TakeFailure(string host, int port)
    {
        if (!_failures.TryRemove(Key(host, port), out var f)) return null;
        return DateTime.UtcNow - f.At <= FailureMemory ? f.Error : null;
    }

    private static string Key(string host, int port) =>
        host.Trim().TrimStart('[').TrimEnd(']').ToLowerInvariant() + ":" + port.ToString(CultureInfo.InvariantCulture);

    private void Record(string host, int port, Exception error)
    {
        var now = DateTime.UtcNow;
        if (_failures.Count > 1000)
            foreach (var (k, v) in _failures)
                if (now - v.At > FailureMemory) _failures.TryRemove(k, out _);
        _failures[Key(host, port)] = (error, now);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException ex)
            {
                _logger.LogWarning("FinTS-Proxy: Verbindung konnte nicht angenommen werden ({Error}).", ex.SocketErrorCode);
                continue;
            }
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using var connection = client;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        lifetime.CancelAfter(MaxTunnelLength);
        var ct = lifetime.Token;
        try
        {
            var downstream = client.GetStream();
            var (head, leftover) = await ReadHeadAsync(downstream, ct);
            if (head is null) return;

            var requestLine = head.Split("\r\n", 2)[0];
            var parts = requestLine.Split(' ');
            if (parts.Length != 3 || !parts[0].Equals("CONNECT", StringComparison.Ordinal) ||
                !TryParseAuthority(parts[1], out var host, out var port))
            {
                await WriteStatusAsync(downstream, "405 Method Not Allowed", ct);
                return;
            }

            var addresses = await _guard.ResolveAllowedAsync(host, ct);
            if (addresses is null)
            {
                _logger.LogWarning("FinTS-Proxy: Verbindung zu {Host}:{Port} abgelehnt (Adresse nicht zulässig).", host, port);
                Record(host, port, new FinTsAddressRefusedException(host));
                await WriteStatusAsync(downstream, "403 Forbidden", ct);
                return;
            }

            using var upstream = await ConnectAsync(addresses, port, ct);
            if (upstream is null)
            {
                await WriteStatusAsync(downstream, "502 Bad Gateway", ct);
                return;
            }
            // Socket errors are recorded by ConnectAsync; a success clears an older failure.
            _failures.TryRemove(Key(host, port), out _);

            await downstream.WriteAsync("HTTP/1.1 200 Connection Established\r\n\r\n"u8.ToArray(), ct);
            var upstreamStream = upstream.GetStream();
            if (leftover.Length > 0) await upstreamStream.WriteAsync(leftover, ct);

            var toBank   = downstream.CopyToAsync(upstreamStream, ct);
            var fromBank = upstreamStream.CopyToAsync(downstream, ct);
            await Task.WhenAny(toBank, fromBank);

            async Task<TcpClient?> ConnectAsync(IPAddress[] candidates, int targetPort, CancellationToken token)
            {
                Exception? last = null;
                foreach (var address in candidates)
                {
                    var tcp = new TcpClient(address.AddressFamily);
                    using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
                    attempt.CancelAfter(ConnectTimeout);
                    try
                    {
                        await tcp.ConnectAsync(address, targetPort, attempt.Token);
                        return tcp;
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        tcp.Dispose();
                        last = new TimeoutException("Connect timed out.");
                    }
                    catch (SocketException ex)
                    {
                        tcp.Dispose();
                        last = ex;
                    }
                }
                Record(host, targetPort, last ?? new SocketException((int)SocketError.HostUnreachable));
                return null;
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The client or the bank closed the connection, or the tunnel hit its time limit.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "FinTS-Proxy: unerwarteter Fehler in einer Verbindung.");
        }
    }

    // Reads up to the empty line that ends the request head. Bytes after it (none for a CONNECT
    // client that waits for the 200, but allowed by HTTP) are handed on to the tunnel.
    private static async Task<(string? Head, byte[] Leftover)> ReadHeadAsync(NetworkStream stream, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(HeadTimeout);
        var buffer = new byte[MaxHeadBytes];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token);
            if (read == 0) return (null, []);
            length += read;
            var end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (end >= 0)
                return (Encoding.ASCII.GetString(buffer, 0, end), buffer[(end + 4)..length]);
        }
        return (null, []);
    }

    // "host:port" or "[v6]:port".
    public static bool TryParseAuthority(string authority, out string host, out int port)
    {
        host = ""; port = 0;
        int colon;
        if (authority.StartsWith('['))
        {
            var close = authority.IndexOf(']');
            if (close < 0 || close + 1 >= authority.Length || authority[close + 1] != ':') return false;
            host = authority[1..close];
            colon = close + 1;
        }
        else
        {
            colon = authority.LastIndexOf(':');
            if (colon <= 0) return false;
            host = authority[..colon];
        }
        return int.TryParse(authority[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port)
               && port is >= 1 and <= 65535 && host.Length > 0;
    }

    private static Task WriteStatusAsync(NetworkStream stream, string status, CancellationToken ct) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), ct).AsTask();

    // Idempotent: FinTsEgressInstaller.StopAsync disposes the proxy and the container disposes the
    // singleton again at shutdown. The second call used to hit the disposed CancellationTokenSource
    // (ObjectDisposedException at every container stop).
    private int _disposed;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _listener.Stop();
        if (_acceptLoop is not null)
        {
            try { await _acceptLoop; } catch { /* stopping */ }
        }
        _stop.Dispose();
    }
}

// Starts the FinTS egress proxy with the app and makes it the proxy of every HttpWebRequest in the
// process (only libfintx uses HttpWebRequest; HttpClient instances are not affected). An outbound
// proxy of the host (HTTPS_PROXY) is therefore not used for FinTS connections.
public sealed class FinTsEgressInstaller(FinTsEgressProxy proxy, FinTsAddressGuard guard, ILogger<FinTsEgressInstaller> logger) : IHostedService
{
    private IWebProxy? _previous;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        proxy.Start();
        _previous = WebRequest.DefaultWebProxy;
        WebRequest.DefaultWebProxy = proxy;
        if (guard.AllowPrivateHosts)
            logger.LogWarning("{Key}=true: Bank-Verbindungen (FinTS) dürfen auch Adressen im lokalen Netz und auf diesem Server erreichen. Nur für einen Bank-Testserver oder ein FinTS-Gateway im eigenen Netz gedacht.",
                FinTsAddressGuard.AllowPrivateHostsKey);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (ReferenceEquals(WebRequest.DefaultWebProxy, proxy)) WebRequest.DefaultWebProxy = _previous;
        await proxy.DisposeAsync();
    }
}
