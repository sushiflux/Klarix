using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Klarix.Api.Versioning;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Run;

// A request taken out of /update. Either a valid request, or a refusal with the code to report; Peek
// holds what could be read for the status file of a refusal (id and versions, only when well-formed).
public sealed record RequestCheck(UpdateRequest? Request, StepFailure? Refusal, RequestPeek Peek);

public sealed record RequestPeek(string? Id, string? FromVersion, string? TargetVersion);

// Claiming and checking the one input the updater takes: /update/request.json, written by the
// app. Nothing in it is trusted before UpdateProtocol.ParseRequest accepted it.
//   Claim:  the file is renamed inside /update to a random name first (atomic, so the app's own
//           "withdraw after 60 s" and the updater never both act on it), then read (no links, at most
//           4 KB) and deleted. /update and /state are different volumes, so a rename straight into /state
//           is not possible; the bytes are copied to /state/runs/<id>/request.json once the id is known.
//   Check:  layout and values (UpdateProtocol), never seen before (replay), not older than 10 minutes
//           and not more than 2 minutes in the future (clock and replay).
public sealed class RequestReader(IFileSystem fs, IClock clock, UpdaterOptions options, RunLog log)
{
    private const int MaxSeenIds = 1000;

    public bool HasRequest() => fs.FileExists(options.RequestPath);

    // The request's bytes, or null when there is none (or it vanished, or it was not a plain file).
    public byte[]? Claim()
    {
        var path = options.RequestPath;
        if (!fs.FileExists(path)) return null;
        if (fs.IsSymlink(path))
        {
            log.Warn("Die Update-Anfrage ist ein symbolischer Link und wurde verworfen.");
            fs.DeleteFile(path);
            return null;
        }

        var claimed = Path.Combine(options.UpdateDir, ".claimed-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)) + ".json");
        try { fs.Move(path, claimed); }
        catch (FileNotFoundException) { return null; }      // withdrawn by the app a moment ago
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not claimed: the app withdraws the request after 60 s and reports "not responding", which
            // is the truth. Usually /update is not writable for the updater's user.
            log.Error("Die Update-Anfrage kann nicht übernommen werden (" + Text.Line(ex.Message) +
                      "). App und Updater müssen mit derselben PUID/PGID laufen und /update beschreiben dürfen.");
            return null;
        }

        try
        {
            if (fs.IsSymlink(claimed))
            {
                log.Warn("Die Update-Anfrage ist ein symbolischer Link und wurde verworfen.");
                return null;
            }
            return fs.ReadAllBytes(claimed, UpdateProtocol.MaxRequestBytes);
        }
        catch (FileTooLargeException)
        {
            log.Warn("Die Update-Anfrage ist größer als 4 KB und wurde verworfen.");
            return [0];   // not JSON: reported as request_invalid when an id cannot be read either
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The app writes the request with mode 600: another PUID than the app's cannot read it.
            log.Error("Die Update-Anfrage ist nicht lesbar (" + Text.Line(ex.Message) +
                      ") und wurde verworfen. App und Updater müssen mit derselben PUID/PGID laufen.");
            return [0];
        }
        finally
        {
            fs.DeleteFile(claimed);
        }
    }

    public RequestCheck Check(byte[] bytes)
    {
        var peek = Peek(bytes);
        var parsed = UpdateProtocol.ParseRequest(bytes);
        if (!parsed.IsValid)
            return new RequestCheck(null, new StepFailure(Codes.RequestInvalid, parsed.Error!.ToString()), peek);

        var request = parsed.Value!;
        if (Seen(request.Id))
            return new RequestCheck(null, new StepFailure(Codes.RequestReplayed), peek);

        if (UpdateProtocol.CheckFreshness(request, clock.UtcNow) is { } stale)
            return new RequestCheck(null, StepFailure.WithDetail(Codes.RequestExpired,
                $"requestedAt {UpdateProtocol.FormatTimestamp(request.RequestedAt)}, now {UpdateProtocol.FormatTimestamp(clock.UtcNow)} ({stale.Code})"), peek);

        return new RequestCheck(request, null, peek);
    }

    // A run directory or an entry in the list of seen ids: the id was used before.
    public bool Seen(string id) =>
        fs.DirectoryExists(Path.Combine(options.RunsDir, id)) || SeenIds().Contains(id, StringComparer.Ordinal);

    public void Remember(string id)
    {
        var ids = SeenIds().Where(x => x != id).ToList();
        ids.Add(id);
        if (ids.Count > MaxSeenIds) ids = ids.Skip(ids.Count - MaxSeenIds).ToList();
        fs.WriteAtomic(options.SeenIdsPath, Encoding.UTF8.GetBytes(string.Join('\n', ids) + "\n"));
    }

    private List<string> SeenIds()
    {
        var text = fs.ReadAllTextOrNull(options.SeenIdsPath, 64 * 1024) ?? "";
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(UpdateProtocol.IsRequestId).ToList();
    }

    // Lenient read of id and versions for the status of a refused request; each only when its shape is right.
    public static RequestPeek Peek(byte[] bytes)
    {
        if (bytes.Length is 0 or > UpdateProtocol.MaxRequestBytes) return new RequestPeek(null, null, null);
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return new RequestPeek(null, null, null);
            string? S(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var id = S("id");
            var from = S("fromVersion");
            var target = S("targetVersion");
            return new RequestPeek(
                UpdateProtocol.IsRequestId(id) ? id : null,
                ReleaseOffers.IsVersionString(from) ? from : null,
                ReleaseOffers.IsVersionString(target) ? target : null);
        }
        catch (JsonException) { return new RequestPeek(null, null, null); }
    }
}
