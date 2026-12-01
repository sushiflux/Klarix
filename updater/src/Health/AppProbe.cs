using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Klarix.Updater.Health;

// What the app answers about itself: GET /api/version (anonymous) -> version (five segments),
// releaseVersion (three) and channel.
public sealed record AppVersion(string Version, string ReleaseVersion, string Channel)
{
    // The version string of the channel's tag scheme: a release reports three segments, the others five.
    public string EntryVersion => Channel == "release" ? ReleaseVersion : Version;
}

public sealed record ProbeResult(bool Healthy, AppVersion? Version);

public interface IAppProbe
{
    Task<ProbeResult> ProbeAsync(CancellationToken ct = default);
}

// Asks the app over the Compose network: http://<service>:<port>/api/health and /api/version, both with
// "Host: localhost" (always allowed by the app's host allowlist; /api/health is exempt anyway).
public sealed class AppProbe(HttpMessageHandler handler, string service, int port) : IAppProbe
{
    private const int MaxBody = 16 * 1024;

    public async Task<ProbeResult> ProbeAsync(CancellationToken ct = default)
    {
        using var client = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        var healthy = await GetAsync(client, "/api/health", ct).ConfigureAwait(false) is { Status: HttpStatusCode.OK };
        AppVersion? version = null;
        if (await GetAsync(client, "/api/version", ct).ConfigureAwait(false) is { Status: HttpStatusCode.OK, Body: { } body })
            version = ParseVersion(body);
        return new ProbeResult(healthy, version);
    }

    private async Task<(HttpStatusCode Status, string? Body)?> GetAsync(HttpClient client, string path, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"http://{service}:{port}{path}"));
            request.Headers.Host = "localhost";
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            return (response.StatusCode, bytes.Length <= MaxBody ? System.Text.Encoding.UTF8.GetString(bytes) : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.IO.IOException)
        {
            if (ct.IsCancellationRequested) throw;
            return null;
        }
    }

    public static AppVersion? ParseVersion(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? S(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            return S("version") is { } version && S("releaseVersion") is { } release && S("channel") is { } channel
                ? new AppVersion(version, release, channel)
                : null;
        }
        catch (JsonException) { return null; }
    }
}
