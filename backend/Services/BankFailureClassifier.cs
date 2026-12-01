using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using Klarix.Api.Localization;
using Klarix.Api.Security;

namespace Klarix.Api.Services;

// A failure of a bank sync that the app can describe itself: a stable code plus a message (in every
// language, see Msg) that is safe to show (host name and a short reason, never the full URL, user
// name, PIN, a raw exception text or a stack trace).
public sealed record BankFailure(string Code, Msg Message);

// Maps the exception chain of a failed FinTS request to a BankFailure. libfintx wraps every
// transport problem in InvalidOperationException("Fehler beim Versenden der HBCI-Nachricht.")
// around the WebException of its HttpWebRequest, so the chain is searched from the innermost
// exception outwards and the first exception that can be told apart reliably decides. Anything
// that cannot be classified returns null; the caller then reports an unexpected error with an
// error id instead of guessing.
public static class BankFailureClassifier
{
    public static BankFailure? Classify(Exception exception, string? finTsUrl)
    {
        var host = HostOf(finTsUrl);
        var chain = new List<Exception>();
        for (var e = exception; e is not null && chain.Count < 10; e = e.InnerException) chain.Add(e);
        if (exception is AggregateException agg) chain.AddRange(agg.InnerExceptions);

        for (var i = chain.Count - 1; i >= 0; i--)
            if (ClassifyOne(chain[i], host) is { } failure) return failure;
        return null;
    }

    // Only the host: the configured URL may carry a path, a query or even credentials. Without a
    // usable host the text "unknown host" (Msg) stands in, so the host is a string or a Msg.
    public static object HostOf(string? finTsUrl) =>
        Uri.TryCreate(finTsUrl, UriKind.Absolute, out var u) && !string.IsNullOrEmpty(u.Host) ? u.Host : Messages.Bank.UnknownHost;

    // True when the request failed at the egress proxy (FinTsEgressProxy refused or could not open
    // the tunnel); the cause recorded by the proxy is then classified instead.
    public static bool IsProxyTunnelFailure(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
            if (e is HttpRequestException { HttpRequestError: HttpRequestError.ProxyTunnelError }) return true;
        return false;
    }

    // A name that does not resolve gets the same code and text as an internal address on purpose,
    // so the answers cannot be used to probe which internal names exist (see FinTsAddressGuard).
    private static BankFailure NotAllowed(object host) =>
        new(ErrorCodes.BankUrlNotAllowed, FinTsAddressGuard.RefusedMessage(host));

    private static BankFailure Unreachable(object host, Msg reason) =>
        new(ErrorCodes.BankUnreachable, Messages.Bank.Unreachable.With(host, reason));

    private static BankFailure Timeout(object host) =>
        new(ErrorCodes.BankTimeout, Messages.Bank.Timeout.With(host));

    private static BankFailure Tls(object host) =>
        new(ErrorCodes.BankTlsFailed, Messages.Bank.TlsFailed.With(host));

    private static BankFailure Http(object host, int status) =>
        new(ErrorCodes.BankHttpError, Messages.Bank.HttpStatus.With(host, status));

    private static BankFailure? ClassifyOne(Exception ex, object host)
    {
        switch (ex)
        {
            case FinTsAddressRefusedException:
                return NotAllowed(host);

            case SocketException se:
                return ClassifySocket(se.SocketErrorCode, host);

            case AuthenticationException:
                return Tls(host);

            case TimeoutException or TaskCanceledException:
                return Timeout(host);

            case WebException we:
                switch (we.Status)
                {
                    case WebExceptionStatus.Timeout:
                        return Timeout(host);
                    case WebExceptionStatus.NameResolutionFailure:
                        return NotAllowed(host);
                    case WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure:
                        return Tls(host);
                    case WebExceptionStatus.ConnectFailure:
                        return Unreachable(host, Messages.Bank.ReasonConnectFailed);
                    case WebExceptionStatus.ProtocolError when we.Response is HttpWebResponse r:
                        return Http(host, (int)r.StatusCode);
                    default:
                        return null;
                }

            case HttpRequestException hre:
                if (hre.StatusCode is { } code) return Http(host, (int)code);
                return hre.HttpRequestError switch
                {
                    HttpRequestError.NameResolutionError => NotAllowed(host),
                    HttpRequestError.SecureConnectionError => Tls(host),
                    HttpRequestError.ConnectionError => Unreachable(host, Messages.Bank.ReasonConnectFailed),
                    _ => null,
                };

            // The server answered with HTTP 200 but the body is not the base64 FinTS message
            // libfintx expects (typically an HTML page of a web server or a login portal).
            case FormatException:
                return new BankFailure(ErrorCodes.BankInvalidResponse, Messages.Bank.InvalidResponse.With(host));

            default:
                return null;
        }
    }

    private static BankFailure? ClassifySocket(SocketError error, object host) => error switch
    {
        SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData
            => NotAllowed(host),
        SocketError.ConnectionRefused
            => Unreachable(host, Messages.Bank.ReasonConnectionRefused),
        SocketError.TimedOut
            => Timeout(host),
        SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.NetworkDown or SocketError.HostDown
            => Unreachable(host, Messages.Bank.ReasonNetworkUnreachable),
        _ => null,
    };
}
