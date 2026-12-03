using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Run;

namespace Klarix.Updater.Release;

public interface IReleaseSource
{
    // The published offers (drafts and foreign tags left out). Throws StepFailure(source_failed).
    Task<IReadOnlyList<ReleaseOffer>> FetchAsync(CancellationToken ct = default);
}

// The updater asks GitHub ITSELF which releases exist: the app's request names a version,
// but only a version found here can be installed. Same address, headers, size cap and tag scheme as the
// app's check (UpdateCheckService.FetchAsync); a generic User-Agent, no instance data in the request.
public sealed class ReleaseSource(HttpMessageHandler handler, string apiBase, string repository) : IReleaseSource
{
    public const int MaxResponseBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public string Url => $"{apiBase.TrimEnd('/')}/repos/{repository}/releases?per_page=30";

    public async Task<IReadOnlyList<ReleaseOffer>> FetchAsync(CancellationToken ct = default)
    {
        using var client = new HttpClient(handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, Url);
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.TryAddWithoutValidation("User-Agent", "Klarix-Updater");

        byte[] body;
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                throw new StepFailure(Codes.SourceFailed, "http_" + ((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture));
            body = await ReadCappedAsync(response, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new StepFailure(Codes.SourceFailed, "timeout");
        }
        catch (HttpRequestException ex)
        {
            throw StepFailure.WithDetail(Codes.SourceFailed, ex.Message, "connect");
        }
        return Parse(body);
    }

    private static async Task<byte[]> ReadCappedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxResponseBytes) throw new StepFailure(Codes.SourceFailed, "too_large");
        }
        return buffer.ToArray();
    }

    private static string[]? AssetNames(JsonElement rel)
    {
        if (!rel.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        var names = new List<string>();
        foreach (var a in assets.EnumerateArray())
            if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() is { } s)
                names.Add(s);
        return names.ToArray();
    }

    // The release list: a JSON array of objects; drafts and tags outside our scheme are skipped.
    public static IReadOnlyList<ReleaseOffer> Parse(byte[] body)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 64 }); }
        catch (JsonException) { throw new StepFailure(Codes.SourceFailed, "not_json"); }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new StepFailure(Codes.SourceFailed, "not_a_list");
            var offers = new List<ReleaseOffer>();
            foreach (var rel in doc.RootElement.EnumerateArray())
            {
                if (rel.ValueKind != JsonValueKind.Object) continue;
                if (rel.TryGetProperty("draft", out var draft) && draft.ValueKind != JsonValueKind.False) continue;
                var tag = rel.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                if (!ReleaseOffers.TryParseTag(tag, out var offer)) continue;
                // The same rule as the app's offer list (UpdateCheckService, same ReleaseOffers file): a release without the
                // server assets (desktop-only) is no target for this installation. No "assets" property: not judged by assets.
                if (!ReleaseOffers.CarriesServerAssets(AssetNames(rel))) continue;
                offers.Add(offer);
            }
            return offers;
        }
    }
}
