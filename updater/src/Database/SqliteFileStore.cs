using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Docker;
using Klarix.Updater.Run;

namespace Klarix.Updater.Database;

// IDataStore through a helper container: every call is one "docker run" of the updater's own image with the "db" command
// (DataCommand), the app's data folder at /data and the updater's backup folder at /backups, as the app's user, without
// network, capabilities or a writable root file system. The helper's answer is one line of JSON on stdout.
//
// One helper at a time per installation, under a fixed name (<project>-updater-db): a second one could not start while a
// left-over one still works on the files, and the recovery can find and wait for it (SettleLeftoverHelperAsync).
public sealed partial class SqliteFileStore(IDocker docker, UpdaterOptions options) : IDataStore
{
    public const string HelperKind = "db";

    // The longest time each verb may take. Copy, check and restore read the whole file (a few GB at most for a household
    // database); a timeout removes the helper, so a verb never keeps running behind the updater's back.
    public static readonly TimeSpan InspectTimeout = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan FingerprintTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan CopyTimeout = TimeSpan.FromHours(2);
    public static readonly TimeSpan SealTimeout = TimeSpan.FromHours(1);
    public static readonly TimeSpan PruneTimeout = TimeSpan.FromMinutes(2);

    // How long a check before each call waits for a helper of the same name that is still running.
    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(30);

    public static string HelperName(string project) => project + "-updater-db";

    public static HelperContainer Helper(UpdaterOptions o, DataStoreTarget t, IReadOnlyList<string> verb) => new(
        Image: t.Image,
        Name: HelperName(t.Project),
        Detach: false,
        User: t.User,
        GroupAdd: [],
        Mounts: [t.DataMount, t.BackupsMount],
        Environment: new Dictionary<string, string>(),
        Labels: new Dictionary<string, string> { [SelfUpdate.HelperLabel] = HelperKind },
        Entrypoint: o.ProgramPath,
        Command: ["db", .. verb],
        Tmpfs: true);

    public async Task<DataFileInfo> InspectAsync(DataStoreTarget target, CancellationToken ct = default)
    {
        using var doc = await CallAsync(target, ["inspect"], InspectTimeout, ct).ConfigureAwait(false);
        var r = doc.RootElement;
        return new DataFileInfo(
            Bool(r, "databaseExists"),
            Long(r, "databaseBytes"),
            Long(r, "walBytes"),
            OptionalLong(r, "dataFreeBytes"),
            OptionalString(r, "dataFreeError"),
            OptionalLong(r, "backupsFreeBytes"),
            OptionalString(r, "backupsFreeError"),
            StringArray(r, "leftovers"));
    }

    public async Task<Fingerprint> FingerprintAsync(DataStoreTarget target, CancellationToken ct = default)
    {
        using var doc = await CallAsync(target, ["fingerprint"], FingerprintTimeout, ct).ConfigureAwait(false);
        var hash = RequiredString(doc.RootElement, "schemaHash");
        if (hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower)) throw Bad("schemaHash");
        return new Fingerprint(StringArray(doc.RootElement, "migrations"), hash);
    }

    public async Task BackupAsync(DataStoreTarget target, string file, CancellationToken ct = default)
    {
        RequireName(file);
        using var _ = await CallAsync(target, ["backup", file], CopyTimeout, ct).ConfigureAwait(false);
    }

    public async Task<BackupCheck> VerifyAsync(DataStoreTarget target, string file, CancellationToken ct = default)
    {
        RequireName(file);
        using var doc = await CallAsync(target, ["verify", file], CopyTimeout, ct).ConfigureAwait(false);
        var r = doc.RootElement;
        var sha = RequiredString(r, "sha256");
        if (sha.Length != 64 || !sha.All(char.IsAsciiHexDigitLower)) throw Bad("sha256");
        return new BackupCheck((int)Long(r, "tables"), Long(r, "rows"), (int)Long(r, "migrations"), sha);
    }

    public async Task<RestoreOutcome> RestoreAsync(DataStoreTarget target, string file, string stamp, CancellationToken ct = default)
    {
        RequireName(file);
        using var doc = await CallAsync(target, ["restore", file, stamp], CopyTimeout, ct).ConfigureAwait(false);
        return new RestoreOutcome(Bool(doc.RootElement, "alreadyDone"), OptionalString(doc.RootElement, "archivedAs"));
    }

    public async Task<SealOutcome> SealAsync(DataStoreTarget target, string file, CancellationToken ct = default)
    {
        RequireName(file);
        using var doc = await CallAsync(target, ["seal", file], SealTimeout, ct).ConfigureAwait(false);
        return new SealOutcome(Bool(doc.RootElement, "sealed"), OptionalString(doc.RootElement, "sha256"));
    }

    public async Task<IReadOnlyList<string>> PruneFailedAsync(DataStoreTarget target, CancellationToken ct = default)
    {
        using var doc = await CallAsync(target, ["prune-failed"], PruneTimeout, ct).ConfigureAwait(false);
        return StringArray(doc.RootElement, "removed");
    }

    // A helper that outlived a stopped updater (docker run keeps the container when the client goes away) may still be
    // copying or restoring: it is given the longest time a verb may take, then removed.
    public async Task SettleLeftoverHelperAsync(string project, CancellationToken ct = default)
    {
        var name = HelperName(project);
        try
        {
            // Stopped in time or not: afterwards no helper of this installation is left.
            await docker.WaitContainerAsync(name, CopyTimeout, ct).ConfigureAwait(false);
            await docker.RemoveContainerForcedAsync(name, ct).ConfigureAwait(false);
        }
        catch (DockerException ex) { throw new DatabaseException("helper_" + ex.Reason, ex.Detail); }
    }

    // ── one call ─────────────────────────────────────────────

    private async Task<JsonDocument> CallAsync(DataStoreTarget target, IReadOnlyList<string> verb, TimeSpan timeout, CancellationToken ct)
    {
        var name = HelperName(target.Project);
        HelperOutput output;
        try
        {
            // A helper of the same name: a stopped one (a docker daemon that did not remove it) is removed; a running one
            // means another call still works on the files, so this one refuses instead of racing it.
            if (!await docker.WaitContainerAsync(name, BusyWait, ct).ConfigureAwait(false))
                throw new DatabaseException("helper_busy", $"The helper container {name} is still running.");
            await docker.RemoveContainerForcedAsync(name, ct).ConfigureAwait(false);
            output = await docker.RunCapturedAsync(Helper(options, target, verb), timeout, ct).ConfigureAwait(false);
        }
        catch (DockerException ex) when (ex.Reason == "timeout" && !ct.IsCancellationRequested)
        {
            // The helper is still at work; it must not change files after the updater gave up on it.
            try { await docker.RemoveContainerForcedAsync(name, CancellationToken.None).ConfigureAwait(false); }
            catch (DockerException) { }
            throw new DatabaseException("helper_timeout", $"db {verb[0]} did not finish within {timeout.TotalMinutes:0} minutes. {ex.Detail}");
        }
        catch (DockerException ex) { throw new DatabaseException("helper_" + ex.Reason, ex.Detail); }
        return Parse(verb[0], output);
    }

    // The helper prints one line of JSON (the last non-empty line counts; the .NET host prints nothing else on stdout).
    // Exit 0 with a result, 1 with {"error", "detail"}; 125 to 127 is docker itself (image or program not found).
    internal static JsonDocument Parse(string verb, HelperOutput output)
    {
        var line = output.Stdout.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        JsonDocument? doc = null;
        if (line is not null && line.StartsWith('{'))
        {
            try { doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 4 }); }
            catch (JsonException) { doc = null; }
        }
        if (doc is not null && doc.RootElement.ValueKind != JsonValueKind.Object) { doc.Dispose(); doc = null; }

        if (doc is not null && doc.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
        {
            var reason = error.GetString()!;
            var detail = OptionalString(doc.RootElement, "detail");
            doc.Dispose();
            throw new DatabaseException(ReasonPattern().IsMatch(reason) ? reason : "helper_error", $"db {verb}: {detail ?? reason}");
        }
        if (output.ExitCode == 0 && doc is not null) return doc;

        doc?.Dispose();
        var stderr = output.Stderr.Trim();
        throw new DatabaseException("helper_exit_" + output.ExitCode.ToString(CultureInfo.InvariantCulture),
            $"db {verb} ended with exit code {output.ExitCode}." + (stderr.Length > 0 ? " " + Tail(stderr) : ""));
    }

    private static string Tail(string text) => text.Length <= 2000 ? text : "..." + text[^2000..];

    [GeneratedRegex(@"\A[a-z0-9_]{1,40}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReasonPattern();

    private static void RequireName(string file)
    {
        if (!BackupNames.IsCurrent(file)) throw new DatabaseException("bad_arguments", "Not a backup name of the updater: " + file);
    }

    private static DatabaseException Bad(string member) => new("helper_output", $"The helper's answer has no valid \"{member}\".");

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : throw Bad(name);

    private static long Long(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) && n >= 0 ? n : throw Bad(name);

    private static long? OptionalLong(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) && n >= 0 ? n : throw Bad(name)) : null;

    private static string RequiredString(JsonElement e, string name) => OptionalString(e, name) ?? throw Bad(name);

    private static string? OptionalString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<string> StringArray(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array) throw Bad(name);
        var list = new List<string>();
        foreach (var item in v.EnumerateArray())
            list.Add(item.ValueKind == JsonValueKind.String ? item.GetString()! : throw Bad(name));
        return list;
    }
}
