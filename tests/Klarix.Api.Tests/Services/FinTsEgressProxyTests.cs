using System.Net;
using System.Net.Sockets;
using System.Text;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using libfintx.FinTS;
using libfintx.FinTS.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace Klarix.Api.Tests.Services;

// Connect-time SSRF guard (review wave 6 MEDIUM 6, pentest M1): the in-process CONNECT proxy that
// every FinTS request goes through. The resolver is faked, so "DNS rebinding" (a name that is public
// at the check before the sync and internal at connect time) can be reproduced exactly.
public sealed class FinTsEgressProxyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Counts accepted connections and echoes every byte back.
    internal sealed class EchoServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private int _connections;
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public int Connections => Volatile.Read(ref _connections);

        public EchoServer()
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
                    catch { return; }
                    Interlocked.Increment(ref _connections);
                    _ = Task.Run(async () =>
                    {
                        using (client)
                        {
                            try { await client.GetStream().CopyToAsync(client.GetStream(), _stop.Token); }
                            catch { /* closed */ }
                        }
                    });
                }
            });
        }

        public void Dispose() { _stop.Cancel(); _listener.Stop(); }
    }

    internal static FinTsEgressProxy Proxy(bool allowPrivate, Func<string, IPAddress[]> dns)
    {
        var guard = new FinTsAddressGuard(allowPrivate, (host, _) =>
        {
            var ips = dns(host);
            return ips.Length == 0
                ? Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound))
                : Task.FromResult(ips);
        });
        var proxy = new FinTsEgressProxy(guard, NullLogger<FinTsEgressProxy>.Instance);
        proxy.Start();
        return proxy;
    }

    private static async Task<(string Status, NetworkStream Stream, TcpClient Client)> ConnectAsync(FinTsEgressProxy proxy, string request)
    {
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, proxy.Address!.Port, Ct);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), Ct);
        var buffer = new byte[1024];
        var sb = new StringBuilder();
        while (!sb.ToString().Contains("\r\n\r\n"))
        {
            var n = await stream.ReadAsync(buffer, Ct);
            if (n == 0) break;
            sb.Append(Encoding.ASCII.GetString(buffer, 0, n));
        }
        return (sb.ToString().Split("\r\n")[0], stream, client);
    }

    [Fact]
    public async Task A_target_that_resolves_to_loopback_is_refused_and_never_connected_to()
    {
        using var bank = new EchoServer();
        await using var proxy = Proxy(false, _ => [IPAddress.Loopback]);

        var (status, _, client) = await ConnectAsync(proxy, $"CONNECT rebind.bank.example:{bank.Port} HTTP/1.1\r\nHost: rebind.bank.example:{bank.Port}\r\n\r\n");
        client.Dispose();

        Assert.Equal("HTTP/1.1 403 Forbidden", status);
        Assert.Equal(0, bank.Connections);
        Assert.IsType<FinTsAddressRefusedException>(proxy.TakeFailure("rebind.bank.example", bank.Port));
    }

    [Fact]
    public async Task Dns_rebinding_between_the_check_and_the_connection_is_caught_at_connect_time()
    {
        using var bank = new EchoServer();
        var calls = 0;
        // First answer (the check before the sync) is public, every later one (the proxy) internal.
        var dns = (string _) => Interlocked.Increment(ref calls) == 1 ? new[] { IPAddress.Parse("193.150.166.1") } : [IPAddress.Loopback];
        var guard = new FinTsAddressGuard(false, (h, _) => Task.FromResult(dns(h)));
        Assert.Null(await guard.CheckUrlAsync($"https://rebind.bank.example:{bank.Port}/", Ct));

        await using var proxy = new FinTsEgressProxy(guard, NullLogger<FinTsEgressProxy>.Instance);
        proxy.Start();
        var (status, _, client) = await ConnectAsync(proxy, $"CONNECT rebind.bank.example:{bank.Port} HTTP/1.1\r\n\r\n");
        client.Dispose();

        Assert.Equal("HTTP/1.1 403 Forbidden", status);
        Assert.Equal(0, bank.Connections);
    }

    [Fact]
    public async Task An_allowed_target_gets_a_working_tunnel()
    {
        using var bank = new EchoServer();
        await using var proxy = Proxy(true, _ => [IPAddress.Loopback]);

        var (status, stream, client) = await ConnectAsync(proxy, $"CONNECT gateway.lan:{bank.Port} HTTP/1.1\r\n\r\n");
        using (client)
        {
            Assert.Equal("HTTP/1.1 200 Connection Established", status);
            await stream.WriteAsync("ping"u8.ToArray(), Ct);
            var buffer = new byte[4];
            var read = 0;
            while (read < 4) read += await stream.ReadAsync(buffer.AsMemory(read), Ct);
            Assert.Equal("ping", Encoding.ASCII.GetString(buffer));
        }
        Assert.Equal(1, bank.Connections);
    }

    [Fact]
    public async Task A_refused_connection_is_recorded_as_the_socket_error()
    {
        await using var proxy = Proxy(true, _ => [IPAddress.Loopback]);
        var port = FreePort();

        var (status, _, client) = await ConnectAsync(proxy, $"CONNECT gateway.lan:{port} HTTP/1.1\r\n\r\n");
        client.Dispose();

        Assert.Equal("HTTP/1.1 502 Bad Gateway", status);
        var failure = Assert.IsType<SocketException>(proxy.TakeFailure("gateway.lan", port));
        Assert.Equal(SocketError.ConnectionRefused, failure.SocketErrorCode);
        Assert.Null(proxy.TakeFailure("gateway.lan", port));   // taken once
    }

    [Theory]
    [InlineData("GET http://example.org/ HTTP/1.1\r\nHost: example.org\r\n\r\n")]
    [InlineData("POST https://example.org/ HTTP/1.1\r\n\r\n")]
    [InlineData("CONNECT example.org HTTP/1.1\r\n\r\n")]           // no port
    [InlineData("CONNECT example.org:99999 HTTP/1.1\r\n\r\n")]
    public async Task Anything_but_a_well_formed_CONNECT_is_refused(string request)
    {
        await using var proxy = Proxy(true, _ => [IPAddress.Loopback]);
        var (status, _, client) = await ConnectAsync(proxy, request);
        client.Dispose();
        Assert.Equal("HTTP/1.1 405 Method Not Allowed", status);
    }

    [Fact]
    public async Task An_ip_literal_target_is_checked_without_dns()
    {
        using var bank = new EchoServer();
        await using var proxy = Proxy(false, _ => throw new InvalidOperationException("DNS must not be asked for a literal"));
        var (status, _, client) = await ConnectAsync(proxy, $"CONNECT [::1]:{bank.Port} HTTP/1.1\r\n\r\n");
        client.Dispose();
        Assert.Equal("HTTP/1.1 403 Forbidden", status);
        Assert.Equal(0, bank.Connections);
    }

    [Theory]
    [InlineData("bank.example:443", "bank.example", 443)]
    [InlineData("[2001:db8::1]:8443", "2001:db8::1", 8443)]
    [InlineData("10.0.0.1:1", "10.0.0.1", 1)]
    public void Authorities_are_parsed(string authority, string host, int port)
    {
        Assert.True(FinTsEgressProxy.TryParseAuthority(authority, out var h, out var p));
        Assert.Equal(host, h);
        Assert.Equal(port, p);
    }

    // Container stop: the hosted installer disposes the proxy, then the DI container disposes the singleton again.
    [Fact]
    public async Task Disposing_twice_does_not_throw()
    {
        var proxy = Proxy(false, _ => [IPAddress.Loopback]);
        await proxy.DisposeAsync();
        await proxy.DisposeAsync();
    }

    [Fact]
    public async Task A_proxy_that_was_never_started_can_be_disposed_twice()
    {
        var proxy = new FinTsEgressProxy(new FinTsAddressGuard(false, (_, _) => Task.FromResult<IPAddress[]>([])), NullLogger<FinTsEgressProxy>.Instance);
        await proxy.DisposeAsync();
        await proxy.DisposeAsync();
    }

    internal static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}

// libfintx itself through the proxy, installed the way the app installs it (WebRequest.DefaultWebProxy).
// That setting is process-wide, so this collection runs alone, after the parallel tests.
[CollectionDefinition(nameof(GlobalWebProxyCollection), DisableParallelization = true)]
public sealed class GlobalWebProxyCollection;

[Collection(nameof(GlobalWebProxyCollection))]
public sealed class FinTsEgressThroughLibfintxTests
{
    private static async Task<Exception> SyncThroughAsync(FinTsEgressProxy proxy, string url)
    {
        var previous = WebRequest.DefaultWebProxy;
        WebRequest.DefaultWebProxy = proxy;
        try
        {
            var client = new FinTsClient(new ConnectionDetails
            {
                Blz = 12345678, UserId = "user", Pin = TestSecrets.Value("pin"), Url = url, FinTSVersion = FinTsVersion.v300,
            }, loggerFactory: NullLoggerFactory.Instance);
            return await Assert.ThrowsAnyAsync<Exception>(() => client.Synchronization());
        }
        finally
        {
            WebRequest.DefaultWebProxy = previous;
        }
    }

    [Fact]
    public async Task A_rebound_bank_host_ends_as_bank_url_not_allowed_without_reaching_the_target()
    {
        using var bank = new FinTsEgressProxyTests.EchoServer();
        await using var proxy = FinTsEgressProxyTests.Proxy(false, _ => [IPAddress.Loopback]);
        var url = $"https://rebind.bank.example:{bank.Port}/fints";

        var ex = await SyncThroughAsync(proxy, url);

        Assert.True(BankFailureClassifier.IsProxyTunnelFailure(ex), ex.ToString());
        var cause = proxy.TakeFailure("rebind.bank.example", bank.Port);
        Assert.NotNull(cause);
        var failure = BankFailureClassifier.Classify(cause, url);
        Assert.NotNull(failure);
        Assert.Equal("bank.url_not_allowed", failure.Code);
        Assert.Equal(0, bank.Connections);
    }

    // The real shutdown sequence: the hosted installer stops (and disposes) the proxy, then the container
    // disposes the singleton once more. Neither step may throw, and the process-wide proxy is restored.
    [Fact]
    public async Task Stopping_the_installer_and_then_disposing_the_proxy_does_not_throw()
    {
        var previous = WebRequest.DefaultWebProxy;
        try
        {
            var guard = new FinTsAddressGuard(false, (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Loopback]));
            var proxy = new FinTsEgressProxy(guard, NullLogger<FinTsEgressProxy>.Instance);
            var installer = new FinTsEgressInstaller(proxy, guard, NullLogger<FinTsEgressInstaller>.Instance);

            await installer.StartAsync(TestContext.Current.CancellationToken);
            Assert.Same(proxy, WebRequest.DefaultWebProxy);

            await installer.StopAsync(TestContext.Current.CancellationToken);
            await proxy.DisposeAsync();

            Assert.Same(previous, WebRequest.DefaultWebProxy);
        }
        finally
        {
            WebRequest.DefaultWebProxy = previous;
        }
    }

    [Fact]
    public async Task With_the_escape_hatch_a_closed_port_stays_bank_unreachable()
    {
        await using var proxy = FinTsEgressProxyTests.Proxy(true, _ => [IPAddress.Loopback]);
        var port = FinTsEgressProxyTests.FreePort();
        var url = $"https://127.0.0.1:{port}/fints";

        var ex = await SyncThroughAsync(proxy, url);

        Assert.True(BankFailureClassifier.IsProxyTunnelFailure(ex), ex.ToString());
        var failure = BankFailureClassifier.Classify(proxy.TakeFailure("127.0.0.1", port)!, url);
        Assert.NotNull(failure);
        Assert.Equal("bank.unreachable", failure.Code);
        Assert.Contains("abgelehnt", failure.Message.ToString());
    }
}
