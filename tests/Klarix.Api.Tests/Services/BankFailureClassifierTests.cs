using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using libfintx.FinTS;
using Microsoft.Extensions.Logging.Abstractions;
using libfintx.FinTS.Data;

namespace Klarix.Api.Tests.Services;

// Failure classes of a bank sync. The "real" tests send a genuine libfintx request to a local
// socket so the exception chain is the one libfintx really produces (it wraps the transport error
// in an InvalidOperationException); the synthetic tests cover the cases that need a remote
// condition (routing, HTTP-level statuses of .NET's own client).
public class BankFailureClassifierTests
{
    private static readonly string Pin = TestSecrets.Value("pin");   // generated per test run
    private static readonly string BankUser = TestSecrets.Value("user");

    // A minimal TCP server: answers every connection with fixed bytes (or never answers).
    private sealed class FakeBank : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public FakeBank(byte[]? response)
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
                    catch { return; }
                    _ = Task.Run(async () =>
                    {
                        using (client)
                        {
                            try
                            {
                                var stream = client.GetStream();
                                if (response is null) { await Task.Delay(TimeSpan.FromSeconds(30), _stop.Token); return; }
                                var buffer = new byte[8192];
                                _ = await stream.ReadAsync(buffer, _stop.Token);   // one read is enough: the answer does not depend on the request
                                await stream.WriteAsync(response, _stop.Token);
                                await stream.FlushAsync(_stop.Token);
                            }
                            catch { /* the client went away */ }
                        }
                    });
                }
            });
        }

        public static byte[] Http(int status, string reason, string body) =>
            Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {reason}\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}");

        public void Dispose() { _stop.Cancel(); _listener.Stop(); }
    }

    private static async Task<Exception> SyncFailureAsync(string url)
    {
        var client = new FinTsClient(new ConnectionDetails
        {
            Blz = 12345678, UserId = BankUser, Pin = Pin, Url = url, FinTSVersion = FinTsVersion.v300,
        }, loggerFactory: NullLoggerFactory.Instance);
        return await Assert.ThrowsAnyAsync<Exception>(() => client.Synchronization());
    }

    private static void AssertSafe(BankFailure failure, string host)
    {
        Assert.Contains(host, failure.Message.ToString());
        Assert.DoesNotContain(Pin, failure.Message.ToString());
        Assert.DoesNotContain(BankUser, failure.Message.ToString());
        Assert.DoesNotContain("/hbci", failure.Message.ToString());       // path of the URL
        Assert.DoesNotContain("System.", failure.Message.ToString());     // no exception type names
        Assert.DoesNotContain("   at ", failure.Message.ToString());      // no stack trace
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    // ---------- real libfintx requests ----------

    [Fact]
    public async Task A_refused_connection_is_bank_unreachable_with_host_and_reason()
    {
        var url = $"https://127.0.0.1:{FreePort()}/hbci?pin=" + Pin;
        var failure = BankFailureClassifier.Classify(await SyncFailureAsync(url), url);

        Assert.NotNull(failure);
        Assert.Equal("bank.unreachable", failure.Code);
        AssertSafe(failure, "127.0.0.1");
    }

    [Fact]
    // Same code as an internal address (SSRF guard): the answer must not reveal which names exist.
    public async Task An_unresolvable_host_name_is_bank_url_not_allowed_naming_the_name()
    {
        const string url = "https://klarix-no-such-bank.invalid/hbci";
        var failure = BankFailureClassifier.Classify(await SyncFailureAsync(url), url);

        Assert.NotNull(failure);
        Assert.Equal("bank.url_not_allowed", failure.Code);
        AssertSafe(failure, "klarix-no-such-bank.invalid");
    }

    [Fact]
    public async Task A_server_that_does_not_speak_TLS_is_bank_tls_failed()
    {
        using var bank = new FakeBank(Encoding.ASCII.GetBytes("this is not a TLS server\r\n"));
        var url = $"https://127.0.0.1:{bank.Port}/hbci";
        var failure = BankFailureClassifier.Classify(await SyncFailureAsync(url), url);

        Assert.NotNull(failure);
        Assert.Equal("bank.tls_failed", failure.Code);
        AssertSafe(failure, "127.0.0.1");
    }

    [Theory]
    [InlineData(404, "Not Found")]
    [InlineData(500, "Internal Server Error")]
    [InlineData(503, "Service Unavailable")]
    public async Task An_HTTP_error_status_of_the_server_is_bank_http_error_with_the_status(int status, string reason)
    {
        using var bank = new FakeBank(FakeBank.Http(status, reason, "<html>nope</html>"));
        var url = $"http://127.0.0.1:{bank.Port}/hbci";
        var failure = BankFailureClassifier.Classify(await SyncFailureAsync(url), url);

        Assert.NotNull(failure);
        Assert.Equal("bank.http_error", failure.Code);
        Assert.Contains($"HTTP-Status {status}", failure.Message.ToString());
        AssertSafe(failure, "127.0.0.1");
    }

    [Fact]
    public async Task A_web_page_instead_of_a_FinTS_answer_is_bank_invalid_response()
    {
        using var bank = new FakeBank(FakeBank.Http(200, "OK", "<html>Welcome to our portal</html>"));
        var url = $"http://127.0.0.1:{bank.Port}/hbci";
        var failure = BankFailureClassifier.Classify(await SyncFailureAsync(url), url);

        Assert.NotNull(failure);
        Assert.Equal("bank.invalid_response", failure.Code);
        AssertSafe(failure, "127.0.0.1");
    }

    [Fact]
    public async Task A_server_that_never_answers_is_bank_timeout()
    {
        using var bank = new FakeBank(null);
        var url = $"http://127.0.0.1:{bank.Port}/hbci";
        var failure = BankFailureClassifier.Classify(await SyncFailureAsync(url), url);

        Assert.NotNull(failure);
        Assert.Equal("bank.timeout", failure.Code);
        AssertSafe(failure, "127.0.0.1");
    }

    // ---------- synthetic chains ----------

    [Theory]
    [InlineData(SocketError.HostNotFound, "bank.url_not_allowed", "nicht zulässig")]
    [InlineData(SocketError.TryAgain, "bank.url_not_allowed", "nicht zulässig")]
    [InlineData(SocketError.ConnectionRefused, "bank.unreachable", "abgelehnt")]
    [InlineData(SocketError.NetworkUnreachable, "bank.unreachable", "Netzwerk")]
    [InlineData(SocketError.HostUnreachable, "bank.unreachable", "Netzwerk")]
    [InlineData(SocketError.TimedOut, "bank.timeout", "Zeitgrenze")]
    public void Socket_errors_inside_the_libfintx_wrapper_are_told_apart(SocketError error, string code, string reason)
    {
        var ex = new InvalidOperationException("Fehler beim Versenden der HBCI-Nachricht.",
            new WebException("x", new HttpRequestException("y", new SocketException((int)error))));

        var failure = BankFailureClassifier.Classify(ex, "https://bank.example/hbci");

        Assert.NotNull(failure);
        Assert.Equal(code, failure.Code);
        Assert.Contains(reason, failure.Message.ToString());
        Assert.Contains("bank.example", failure.Message.ToString());
    }

    [Theory]
    [InlineData(WebExceptionStatus.Timeout, "bank.timeout")]
    [InlineData(WebExceptionStatus.NameResolutionFailure, "bank.url_not_allowed")]
    [InlineData(WebExceptionStatus.ConnectFailure, "bank.unreachable")]
    [InlineData(WebExceptionStatus.TrustFailure, "bank.tls_failed")]
    [InlineData(WebExceptionStatus.SecureChannelFailure, "bank.tls_failed")]
    public void WebException_statuses_map_to_codes(WebExceptionStatus status, string code)
    {
        var ex = new InvalidOperationException("wrapper", new WebException("x", null, status, null));
        Assert.Equal(code, BankFailureClassifier.Classify(ex, "https://bank.example/")?.Code);
    }

    [Fact]
    public void A_certificate_error_is_bank_tls_failed()
    {
        var ex = new InvalidOperationException("wrapper", new HttpRequestException("ssl", new AuthenticationException("The remote certificate is invalid.")));
        Assert.Equal("bank.tls_failed", BankFailureClassifier.Classify(ex, "https://bank.example/")?.Code);
    }

    [Fact]
    public void HttpRequestException_with_status_or_error_kind_is_mapped()
    {
        Assert.Equal("bank.http_error",
            BankFailureClassifier.Classify(new HttpRequestException("x", null, HttpStatusCode.BadGateway), "https://bank.example/")?.Code);
        Assert.Equal("bank.url_not_allowed",
            BankFailureClassifier.Classify(new HttpRequestException(HttpRequestError.NameResolutionError, "x"), "https://bank.example/")?.Code);
        // A refused or failed proxy tunnel is not classified by itself (the proxy's recorded cause is).
        Assert.Null(BankFailureClassifier.Classify(new HttpRequestException(HttpRequestError.ProxyTunnelError, "x"), "https://bank.example/"));
        Assert.True(BankFailureClassifier.IsProxyTunnelFailure(
            new InvalidOperationException("wrapper", new WebException("x", new HttpRequestException(HttpRequestError.ProxyTunnelError, "y")))));
        Assert.Equal("bank.url_not_allowed",
            BankFailureClassifier.Classify(new FinTsAddressRefusedException("bank.example"), "https://bank.example/")?.Code);
        Assert.Equal("bank.tls_failed",
            BankFailureClassifier.Classify(new HttpRequestException(HttpRequestError.SecureConnectionError, "x"), "https://bank.example/")?.Code);
    }

    [Fact]
    public void An_exception_that_cannot_be_told_apart_is_not_classified_so_it_gets_an_error_id()
    {
        Assert.Null(BankFailureClassifier.Classify(new NullReferenceException(), "https://bank.example/"));
        Assert.Null(BankFailureClassifier.Classify(new InvalidOperationException("wrapper", new IndexOutOfRangeException()), "https://bank.example/"));
        Assert.Null(BankFailureClassifier.Classify(new WebException("x", WebExceptionStatus.UnknownError), "https://bank.example/"));
    }

    [Fact]
    public void Credentials_in_the_configured_URL_never_reach_the_message()
    {
        var ex = new SocketException((int)SocketError.ConnectionRefused);
        var urlPassword = TestSecrets.Value("pw");
        var urlPin = TestSecrets.Value("pin");
        var failure = BankFailureClassifier.Classify(ex, $"https://alice:{urlPassword}@bank.example:8443/hbci/internal?pin={urlPin}");

        Assert.NotNull(failure);
        Assert.Contains("bank.example", failure.Message.ToString());
        foreach (var leak in new[] { "alice", urlPassword, urlPin, "/hbci", "internal", "8443" })
            Assert.DoesNotContain(leak, failure.Message.ToString());
    }

    [Fact]
    public void An_unparsable_address_still_gives_a_message_without_echoing_it()
    {
        var echoed = TestSecrets.Value("pin");
        var failure = BankFailureClassifier.Classify(new SocketException((int)SocketError.ConnectionRefused), $"not a url with pin={echoed}");
        Assert.NotNull(failure);
        Assert.DoesNotContain(echoed, failure.Message.ToString());
    }

    [Fact]
    public void The_bank_error_codes_are_stable_and_declared()
    {
        string[] expected =
        [
            "bank.sync_failed", "bank.unreachable", "bank.timeout", "bank.tls_failed",
            "bank.http_error", "bank.invalid_response", "bank.rejected", "bank.credentials_unreadable",
        ];
        var values = typeof(ErrorCodes).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        foreach (var code in expected) Assert.Contains(code, values);
    }
}
