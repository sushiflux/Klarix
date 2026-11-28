using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using Klarix.Api.Security;

namespace Klarix.Api.Services;

// A failure of a bank sync that the app can describe itself: a stable code plus a German message
// that is safe to show (host name and a short reason, never the full URL, user name, PIN, a raw
// exception text or a stack trace).
public sealed record BankFailure(string Code, string Message);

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

    // Only the host: the configured URL may carry a path, a query or even credentials.
    public static string HostOf(string? finTsUrl) =>
        Uri.TryCreate(finTsUrl, UriKind.Absolute, out var u) && !string.IsNullOrEmpty(u.Host) ? u.Host : "unbekannter Host";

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
    private static BankFailure NotAllowed(string host) =>
        new(ErrorCodes.BankUrlNotAllowed, FinTsAddressGuard.RefusedMessage(host));

    private static BankFailure Unreachable(string host, string reason) =>
        new(ErrorCodes.BankUnreachable, $"Bank-Server nicht erreichbar ({host}): {reason} Bitte FinTS-Adresse und Internetverbindung prüfen.");

    private static BankFailure Timeout(string host) =>
        new(ErrorCodes.BankTimeout, $"Der Bank-Server ({host}) antwortet nicht innerhalb der Zeitgrenze. Bitte später erneut versuchen oder die FinTS-Adresse prüfen.");

    private static BankFailure Tls(string host) =>
        new(ErrorCodes.BankTlsFailed, $"Die gesicherte Verbindung (TLS) zum Bank-Server ({host}) konnte nicht aufgebaut werden: Das Zertifikat wird nicht akzeptiert oder der Server spricht kein TLS. Bitte FinTS-Adresse prüfen.");

    private static BankFailure Http(string host, int status) =>
        new(ErrorCodes.BankHttpError, $"Der Bank-Server ({host}) hat mit HTTP-Status {status} statt mit einer FinTS-Antwort geantwortet. Die FinTS-Adresse stimmt vermutlich nicht.");

    private static BankFailure? ClassifyOne(Exception ex, string host)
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
                        return Unreachable(host, "Die Verbindung konnte nicht aufgebaut werden.");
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
                    HttpRequestError.ConnectionError => Unreachable(host, "Die Verbindung konnte nicht aufgebaut werden."),
                    _ => null,
                };

            // The server answered with HTTP 200 but the body is not the base64 FinTS message
            // libfintx expects (typically an HTML page of a web server or a login portal).
            case FormatException:
                return new BankFailure(ErrorCodes.BankInvalidResponse,
                    $"Der Bank-Server ({host}) hat keine gültige FinTS-Antwort geliefert. Die FinTS-Adresse stimmt vermutlich nicht.");

            default:
                return null;
        }
    }

    private static BankFailure? ClassifySocket(SocketError error, string host) => error switch
    {
        SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData
            => NotAllowed(host),
        SocketError.ConnectionRefused
            => Unreachable(host, "Der Server hat die Verbindung abgelehnt."),
        SocketError.TimedOut
            => Timeout(host),
        SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.NetworkDown or SocketError.HostDown
            => Unreachable(host, "Der Server ist im Netzwerk nicht erreichbar."),
        _ => null,
    };
}
