using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace Klarix.Api.Versioning;

// ── The files between the app and the updater ───────────────────────────────────────────
//
//   /update/request.json   app -> updater   (UpdateRequest, at most 4 KB)
//   /update/status.json    updater -> app   (UpdateRunStatus, at most 64 KB)
//   /update/updater.json   updater -> app   (UpdaterHeartbeat, every 30 s, at most 4 KB)
//
// This file is shared as source with the updater (it is compiled into both programs together with
// VersionId.cs and ReleaseOffers.cs), so it depends on the BCL only: no ASP.NET, EF or project types.
// The two sides therefore read and write exactly the same bytes.
//
// Trust model: the app writes the request, but a compromised app must not be able to make the updater
// do more than install a genuine, newer release, and the updater must not choke on a hostile status
// file either. So every reader here is strict: size limit first, then well-formed JSON of a small depth
// with no duplicate members, then every member checked against the known layout (unknown members are
// refused, not ignored), then every value checked for its exact shape (UUID, UTC time stamps,
// version strings of our tag scheme, file names without a path, codes without spaces). Nothing in a
// file is ever used as a path, a command or a shell word before it passed these checks.
//
// Layout version: `schema` is `Version` in all three files; the heartbeat also carries `protocol` (the same
// number). A change that an older reader would misread bumps `Version`; the app then refuses one-click and
// shows how to update the updater (a heartbeat of another protocol is recognised by PeekHeartbeat even when
// its other members no longer fit this layout).
//
// Protocol 2 (SQLite everywhere): the updater works on the app's SQLite file instead of a PostgreSQL server.
// App 2 refuses an updater 1 (heartbeat protocol) and the other way round; an updater 2 also refuses a
// request of schema 1, so it never takes a task from an app that still runs on PostgreSQL. The move from the
// last PostgreSQL version to the first SQLite version is run by the installed updater 1, whose last status
// file (schema 1) app 2 must still read: status files of schema 1 are therefore accepted. Their layout is the
// same; only the backup file name and the disk locations differ.

public sealed record UpdateRequester(int UserId, string UserName);

// request.json. Versions are the suffix-less version strings of the tag scheme ("v2026.12.3" for a
// release, "v2026.12.12.0.88" for a beta or nightly).
public sealed record UpdateRequest(
    int Schema,
    string Id,                  // UUID v4, lower case; a request id is never used twice
    string Action,              // "update"
    string FromVersion,         // the version the app runs
    string TargetVersion,       // the offer the admin confirmed
    string TargetChannel,       // release | beta | nightly (the channel of the offer)
    [property: JsonConverter(typeof(UtcTimestampConverter))] DateTime RequestedAt,
    UpdateRequester RequestedBy);

public sealed record UpdateStepStatus(
    string Id,
    string State,               // pending | running | done | failed | skipped
    [property: JsonConverter(typeof(UtcTimestampConverter))] DateTime? StartedAt,
    [property: JsonConverter(typeof(UtcTimestampConverter))] DateTime? EndedAt);

// The failure of a run. The updater never writes a user-facing sentence: the app maps Code and Params
// to a text in the language of the request. Detail is technical text for the log and for admins.
public sealed record UpdateRunError(
    string Code,                // "updater.<name>"
    IReadOnlyList<string>? Params,
    string? Detail,
    string? LogFile);

// status.json
public sealed record UpdateRunStatus(
    int Schema,
    string? RunId,
    string State,               // idle | running | succeeded | refused | failed | rolled_back | rollback_failed | interrupted
    string? Step,
    int StepIndex,
    int StepCount,
    int Progress,               // 0..100
    IReadOnlyList<UpdateStepStatus> Steps,
    string? FromVersion,
    string? TargetVersion,
    string? TargetDigest,       // sha256:<64 hex>
    string? ImageId,            // sha256:<64 hex>
    bool AppOffline,
    bool? MigrationsRan,
    bool? DatabaseRestored,
    string? BackupFile,         // a file name, never a path
    [property: JsonConverter(typeof(UtcTimestampConverter))] DateTime? StartedAt,
    [property: JsonConverter(typeof(UtcTimestampConverter))] DateTime UpdatedAt,
    [property: JsonConverter(typeof(UtcTimestampConverter))] DateTime? FinishedAt,
    UpdateRunError? Error);

// updater.json, rewritten every 30 seconds. The app treats the updater as present while HeartbeatAt is
// younger than HeartbeatMaxAge and Protocol equals UpdateProtocol.Version.
public sealed record UpdaterHeartbeat(
    int Schema,
    int Protocol,
    string Version,             // the updater's own version
    [property: JsonConverter(typeof(UtcTimestampConverter))] DateTime HeartbeatAt,
    bool DockerOk,
    string Project,             // Compose project name of the app container
    string Service,             // Compose service name of the app
    string ChannelTag,          // latest | beta | nightly: the installation's channel (tag of the app image)
    bool Ready,
    string? NotReadyCode);      // "updater.<name>" when Ready is false

// What can be read from a heartbeat even when its layout is not ours (another protocol).
public sealed record HeartbeatPeek(int Protocol, string? Version, DateTime? HeartbeatAt);

// A refusal with a stable technical code (ProtocolErrorCodes) and the JSON member that caused it
// ("requestedBy.userName", never the value). For logs and details, not for users.
public sealed record ProtocolError(string Code, string? Field = null)
{
    public override string ToString() => Field is null ? Code : $"{Code}:{Field}";
}

public sealed record ProtocolResult<T>(T? Value, ProtocolError? Error) where T : class
{
    public bool IsValid => Error is null && Value is not null;
    public static ProtocolResult<T> Ok(T value) => new(value, null);
    public static ProtocolResult<T> Fail(ProtocolError error) => new(null, error);
}

public static partial class UpdateProtocol
{
    // `schema` of every file and `protocol` of the heartbeat.
    public const int Version = 2;
    // The oldest status file schema that is still read (the last run of an updater 1, see the header).
    public const int OldestStatusSchema = 1;

    public const string RequestFileName = "request.json";
    public const string StatusFileName = "status.json";
    public const string HeartbeatFileName = "updater.json";
    public const string RunsDirectoryName = "runs";
    public const string UpdateAction = "update";

    public const int MaxRequestBytes = 4 * 1024;
    public const int MaxStatusBytes = 64 * 1024;
    public const int MaxHeartbeatBytes = 4 * 1024;

    public const int MaxUserNameLength = 64;
    public const int MaxErrorDetailChars = 8 * 1024;
    public const int MaxParamChars = 200;
    public const int MaxParams = 8;
    public const int MaxSteps = 24;
    private const int MaxJsonDepth = 8;

    // A request older than this, or dated further in the future than the tolerance, is refused (replay and
    // clock checks; app and updater share the host clock).
    public static readonly TimeSpan RequestMaxAge = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan RequestMaxFuture = TimeSpan.FromMinutes(2);
    // The updater rewrites its heartbeat every 30 s; the app counts it as present for 90 s.
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan HeartbeatMaxAge = TimeSpan.FromSeconds(90);
    // A request the updater has not claimed after this long is withdrawn by the app.
    public static readonly TimeSpan RequestClaimTimeout = TimeSpan.FromSeconds(60);

    // ── Names ─────────────────────────────────────────────────

    public static class ProtocolErrorCodes
    {
        public const string Empty = "empty";
        public const string TooLarge = "too_large";
        public const string NotJson = "not_json";
        public const string UnknownMember = "unknown_member";
        public const string Missing = "missing";
        public const string Invalid = "invalid";
        public const string SchemaUnsupported = "schema_unsupported";
        public const string ProtocolMismatch = "protocol_mismatch";
        public const string Expired = "expired";
        public const string Future = "future";
    }

    public static class RunStates
    {
        public const string Queued = "queued";          // only the app reports it, never written to status.json
        public const string Idle = "idle";
        public const string Running = "running";
        public const string Succeeded = "succeeded";
        public const string Refused = "refused";
        public const string Failed = "failed";
        public const string RolledBack = "rolled_back";
        public const string RollbackFailed = "rollback_failed";
        public const string Interrupted = "interrupted";

        internal static readonly FrozenSet<string> InFile = new[]
        {
            Idle, Running, Succeeded, Refused, Failed, RolledBack, RollbackFailed, Interrupted,
        }.ToFrozenSet(StringComparer.Ordinal);

        // A run that ended: it has an end time. Everything except succeeded also carries an error.
        internal static bool IsTerminal(string state) => state is not (Idle or Running);
        internal static bool NeedsError(string state) => state is Refused or Failed or RolledBack or RollbackFailed or Interrupted;
    }

    public static class StepIds
    {
        public const string Preflight = "preflight";
        public const string FetchList = "fetch_list";
        public const string Pull = "pull";
        public const string StopApp = "stop_app";
        public const string Backup = "backup";
        public const string BackupVerify = "backup_verify";
        public const string StartApp = "start_app";
        public const string Health = "health";
        public const string Cleanup = "cleanup";
        public const string RollbackImage = "rollback_image";
        public const string RollbackDatabase = "rollback_database";
        public const string RollbackHealth = "rollback_health";

        // The forward steps in order with their weight in the progress bar (sum 100).
        public static readonly IReadOnlyList<(string Id, int Weight)> Forward =
        [
            (Preflight, 5), (FetchList, 5), (Pull, 30), (StopApp, 5), (Backup, 15),
            (BackupVerify, 15), (StartApp, 10), (Health, 10), (Cleanup, 5),
        ];

        internal static readonly FrozenSet<string> All = Forward.Select(s => s.Id)
            .Concat([RollbackImage, RollbackDatabase, RollbackHealth])
            .ToFrozenSet(StringComparer.Ordinal);
    }

    public static class StepStates
    {
        internal static readonly FrozenSet<string> All =
            new[] { "pending", "running", "done", "failed", "skipped" }.ToFrozenSet(StringComparer.Ordinal);
    }

    // The error codes the updater may write (`updater.<name>`), for the app's mapping to texts. A code
    // outside this list is still accepted when it has the right shape (a newer updater); the app then
    // shows its generic text.
    public static class UpdaterErrorCodes
    {
        public static readonly IReadOnlyList<string> All =
        [
            "updater.request_invalid", "updater.request_replayed", "updater.request_expired", "updater.from_mismatch",
            "updater.target_not_offered", "updater.target_outdated", "updater.downgrade", "updater.channel_mismatch",
            "updater.image_pinned", "updater.project_mismatch", "updater.mounts_differ", "updater.reboot_pending",
            "updater.docker_unreachable", "updater.source_failed", "updater.pull_failed", "updater.image_unverified",
            "updater.db_unreachable", "updater.pg_version", "updater.db_privileges", "updater.disk_space",
            "updater.backup_failed", "updater.backup_verify_failed", "updater.start_failed", "updater.health_timeout",
            "updater.version_mismatch", "updater.rollback_failed", "updater.interrupted", "updater.busy",
            "updater.not_responding", "updater.disk_unmeasurable", "updater.recovery_skipped",
        ];

        // Written by updaters of protocol 1 (PostgreSQL) only. The app keeps their texts, so that the last status of an
        // updater of that time (the move to SQLite is its last run) still reads as a sentence.
        public static readonly IReadOnlyList<string> OnlyProtocol1 = ["updater.pg_version", "updater.db_privileges"];
    }

    // Where the space is short (or could not be measured): the third param of updater.disk_space and the
    // first param of updater.disk_unmeasurable. An updater from before this param exists writes
    // updater.disk_space with two params only; the app then keeps its text for the backup directory.
    // DatabaseVolume (PostgreSQL's data directory) is written by updaters of protocol 1 only and stays valid so
    // that their status files are still read; DataVolume (protocol 2) is the app's data folder with klarix.db.
    public static class DiskLocations
    {
        public const string Backups = "backups";
        public const string DatabaseVolume = "database_volume";
        public const string DataVolume = "data_volume";

        public static bool IsKnown(string? location) => location is Backups or DatabaseVolume or DataVolume;
    }

    private const string DiskSpaceCode = "updater.disk_space";
    private const string DiskUnmeasurableCode = "updater.disk_unmeasurable";

    // ── Patterns ──────────────────────────────────────────────

    [GeneratedRegex(@"\A[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UuidV4Pattern();

    // A file name, never a path: no separators, no leading dot, no "..", no spaces or shell characters.
    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,199}\z", RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();

    [GeneratedRegex(@"\Aupdater\.[a-z][a-z0-9_]{0,47}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ErrorCodePattern();

    [GeneratedRegex(@"\Asha256:[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex DigestPattern();

    // Docker Compose project and service names.
    [GeneratedRegex(@"\A[a-z0-9][a-z0-9_-]{0,62}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ComposeNamePattern();

    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?Z\z", RegexOptions.CultureInvariant)]
    internal static partial Regex TimestampPattern();

    // ── JSON ──────────────────────────────────────────────────

    // The one set of options for both programs: camelCase, nulls omitted, unknown members refused, no
    // comments or trailing commas, no duplicate members, shallow nesting. The type information comes from
    // the generated context (no reflection, so it also works in a trimmed single-file updater).
    public static JsonSerializerOptions JsonOptions { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            PropertyNameCaseInsensitive = false,
            AllowTrailingCommas = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowDuplicateProperties = false,
            NumberHandling = JsonNumberHandling.Strict,
            WriteIndented = false,
            MaxDepth = MaxJsonDepth,
            TypeInfoResolver = UpdateProtocolJsonContext.Default,
        };
        options.MakeReadOnly();
        return options;
    }

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        MaxDepth = MaxJsonDepth,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    // ── Layout of the files (members the readers accept) ──────

    private sealed record Shape(string[] Required, string[] Optional);

    private static readonly Shape RequestShape = new(
        ["schema", "id", "action", "fromVersion", "targetVersion", "targetChannel", "requestedAt", "requestedBy"], []);
    private static readonly Shape RequesterShape = new(["userId", "userName"], []);
    private static readonly Shape StatusShape = new(
        ["schema", "state", "updatedAt", "stepIndex", "stepCount", "progress", "steps", "appOffline"],
        ["runId", "step", "fromVersion", "targetVersion", "targetDigest", "imageId",
         "migrationsRan", "databaseRestored", "backupFile", "startedAt", "finishedAt", "error"]);
    private static readonly Shape StepShape = new(["id", "state"], ["startedAt", "endedAt"]);
    private static readonly Shape ErrorShape = new(["code"], ["params", "detail", "logFile"]);
    private static readonly Shape HeartbeatShape = new(
        ["schema", "protocol", "version", "heartbeatAt", "dockerOk", "project", "service", "channelTag", "ready"], ["notReadyCode"]);

    // ── Reading ───────────────────────────────────────────────

    // The string overloads are for tests and tools; the programs read the file's bytes. A text longer
    // than the limit is turned away without being converted.
    public static ProtocolResult<UpdateRequest> ParseRequest(string? json) =>
        json is { Length: > MaxRequestBytes } ? ProtocolResult<UpdateRequest>.Fail(new ProtocolError(ProtocolErrorCodes.TooLarge)) : ParseRequest(Utf8(json));

    public static ProtocolResult<UpdateRunStatus> ParseStatus(string? json) =>
        json is { Length: > MaxStatusBytes } ? ProtocolResult<UpdateRunStatus>.Fail(new ProtocolError(ProtocolErrorCodes.TooLarge)) : ParseStatus(Utf8(json));

    public static ProtocolResult<UpdaterHeartbeat> ParseHeartbeat(string? json) =>
        json is { Length: > MaxHeartbeatBytes } ? ProtocolResult<UpdaterHeartbeat>.Fail(new ProtocolError(ProtocolErrorCodes.TooLarge)) : ParseHeartbeat(Utf8(json));

    public static HeartbeatPeek? PeekHeartbeat(string? json) => PeekHeartbeat(Utf8(json));

    private static byte[] Utf8(string? json) => string.IsNullOrEmpty(json) ? [] : Encoding.UTF8.GetBytes(json);

    public static ProtocolResult<UpdateRequest> ParseRequest(ReadOnlySpan<byte> utf8)
    {
        if (Gate(utf8, MaxRequestBytes) is { } gate) return ProtocolResult<UpdateRequest>.Fail(gate);
        if (Scan(utf8, doc => CheckRequestShape(doc.RootElement)) is { } shape) return ProtocolResult<UpdateRequest>.Fail(shape);
        if (!TryDeserialize(utf8, out UpdateRequest? value, out var failure)) return ProtocolResult<UpdateRequest>.Fail(failure!);
        return Validate(value!) is { } error ? ProtocolResult<UpdateRequest>.Fail(error) : ProtocolResult<UpdateRequest>.Ok(value!);
    }

    public static ProtocolResult<UpdateRunStatus> ParseStatus(ReadOnlySpan<byte> utf8)
    {
        if (Gate(utf8, MaxStatusBytes) is { } gate) return ProtocolResult<UpdateRunStatus>.Fail(gate);
        if (Scan(utf8, doc => CheckStatusShape(doc.RootElement)) is { } shape) return ProtocolResult<UpdateRunStatus>.Fail(shape);
        if (!TryDeserialize(utf8, out UpdateRunStatus? value, out var failure)) return ProtocolResult<UpdateRunStatus>.Fail(failure!);
        return Validate(value!) is { } error ? ProtocolResult<UpdateRunStatus>.Fail(error) : ProtocolResult<UpdateRunStatus>.Ok(value!);
    }

    public static ProtocolResult<UpdaterHeartbeat> ParseHeartbeat(ReadOnlySpan<byte> utf8)
    {
        if (Gate(utf8, MaxHeartbeatBytes) is { } gate) return ProtocolResult<UpdaterHeartbeat>.Fail(gate);
        // Another protocol is reported as such before the layout is judged: its other members may differ.
        if (PeekHeartbeat(utf8) is { } peek && peek.Protocol != Version)
            return ProtocolResult<UpdaterHeartbeat>.Fail(new ProtocolError(ProtocolErrorCodes.ProtocolMismatch, "protocol"));
        if (Scan(utf8, doc => CheckObject(doc.RootElement, HeartbeatShape, "")) is { } shape) return ProtocolResult<UpdaterHeartbeat>.Fail(shape);
        if (!TryDeserialize(utf8, out UpdaterHeartbeat? value, out var failure)) return ProtocolResult<UpdaterHeartbeat>.Fail(failure!);
        return Validate(value!) is { } error ? ProtocolResult<UpdaterHeartbeat>.Fail(error) : ProtocolResult<UpdaterHeartbeat>.Ok(value!);
    }

    // Lenient read of a heartbeat that does not have to fit this layout: its protocol number, and its
    // version and time when they look right. Null when the bytes are no JSON object with an integer
    // `protocol`. Lets the app say "updater outdated" for a newer updater instead of "not there".
    public static HeartbeatPeek? PeekHeartbeat(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IsEmpty || utf8.Length > MaxHeartbeatBytes) return null;
        try
        {
            using var doc = JsonDocument.Parse(utf8.ToArray(), DocumentOptions);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("protocol", out var p) || p.ValueKind != JsonValueKind.Number || !p.TryGetInt32(out var protocol))
                return null;

            string? version = null;
            if (root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String && ReleaseOffers.IsVersionString(v.GetString()))
                version = v.GetString();
            DateTime? at = null;
            if (root.TryGetProperty("heartbeatAt", out var h) && h.ValueKind == JsonValueKind.String && TryParseTimestamp(h.GetString(), out var parsed))
                at = parsed;
            return new HeartbeatPeek(protocol, version, at);
        }
        catch (JsonException) { return null; }
    }

    // Size and emptiness: the first check, before anything is parsed.
    private static ProtocolError? Gate(ReadOnlySpan<byte> utf8, int max)
    {
        if (utf8.Length > max) return new ProtocolError(ProtocolErrorCodes.TooLarge);
        return utf8.IsEmpty ? new ProtocolError(ProtocolErrorCodes.Empty) : null;
    }

    // Parses the document (depth, comments, duplicates) and runs the layout check on it.
    private static ProtocolError? Scan(ReadOnlySpan<byte> utf8, Func<JsonDocument, ProtocolError?> check)
    {
        try
        {
            using var doc = JsonDocument.Parse(utf8.ToArray(), DocumentOptions);
            return check(doc);
        }
        catch (JsonException) { return new ProtocolError(ProtocolErrorCodes.NotJson); }
    }

    // The type information of the shared options (so MaxDepth and the other limits apply to it as well).
    private static JsonTypeInfo<T> Info<T>() => (JsonTypeInfo<T>)JsonOptions.GetTypeInfo(typeof(T));

    private static bool TryDeserialize<T>(ReadOnlySpan<byte> utf8, out T? value, out ProtocolError? failure) where T : class
    {
        try
        {
            value = JsonSerializer.Deserialize(utf8, Info<T>());
            failure = value is null ? new ProtocolError(ProtocolErrorCodes.Invalid) : null;
            return value is not null;
        }
        catch (JsonException ex)
        {
            value = null;
            // Unmapped members were already turned away by the layout check; what is left is a wrong type
            // or an unreadable time stamp. The path names the member, never its value.
            failure = new ProtocolError(ProtocolErrorCodes.Invalid, SafeField(ex.Path));
            return false;
        }
    }

    // ── Layout check ──────────────────────────────────────────

    private static ProtocolError? CheckRequestShape(JsonElement root)
    {
        if (CheckObject(root, RequestShape, "") is { } e) return e;
        return CheckObject(root.GetProperty("requestedBy"), RequesterShape, "requestedBy");
    }

    private static ProtocolError? CheckStatusShape(JsonElement root)
    {
        if (CheckObject(root, StatusShape, "") is { } e) return e;

        if (root.TryGetProperty("steps", out var steps) && steps.ValueKind != JsonValueKind.Null)
        {
            if (steps.ValueKind != JsonValueKind.Array) return Bad("steps");
            if (steps.GetArrayLength() > MaxSteps) return Bad("steps");
            var i = 0;
            foreach (var step in steps.EnumerateArray())
                if (CheckObject(step, StepShape, $"steps[{i++}]") is { } se) return se;
        }

        if (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
        {
            if (CheckObject(error, ErrorShape, "error") is { } ee) return ee;
            if (error.TryGetProperty("params", out var ps) && ps.ValueKind != JsonValueKind.Null && ps.ValueKind != JsonValueKind.Array)
                return Bad("error.params");
        }
        return null;
    }

    // Every member must be known, every required member present and not null.
    private static ProtocolError? CheckObject(JsonElement element, Shape shape, string path)
    {
        if (element.ValueKind != JsonValueKind.Object) return Bad(path.Length == 0 ? "$" : path);
        foreach (var property in element.EnumerateObject())
        {
            if (!shape.Required.Contains(property.Name, StringComparer.Ordinal) && !shape.Optional.Contains(property.Name, StringComparer.Ordinal))
                return new ProtocolError(ProtocolErrorCodes.UnknownMember, Join(path, SafeName(property.Name)));
        }
        foreach (var name in shape.Required)
        {
            if (!element.TryGetProperty(name, out var value)) return new ProtocolError(ProtocolErrorCodes.Missing, Join(path, name));
            if (value.ValueKind == JsonValueKind.Null) return Bad(Join(path, name));
        }
        return null;
    }

    private static string Join(string path, string name) => path.Length == 0 ? name : path + "." + name;

    // Member names come from a file an attacker may have written: they reach a log line, so only plain
    // characters survive and the length is cut.
    private static string SafeName(string name)
    {
        var sb = new StringBuilder(Math.Min(name.Length, 48));
        foreach (var c in name.Take(48))
            sb.Append(char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '?');
        return sb.ToString();
    }

    private static string? SafeField(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var sb = new StringBuilder(Math.Min(path.Length, 64));
        foreach (var c in path.Take(64))
            sb.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '[' or ']' or '$' ? c : '?');
        return sb.ToString();
    }

    private static ProtocolError Bad(string field) => new(ProtocolErrorCodes.Invalid, field);

    // ── Validation (used after reading and before writing) ────

    public static ProtocolError? Validate(UpdateRequest r)
    {
        if (r.Schema != Version) return new ProtocolError(ProtocolErrorCodes.SchemaUnsupported, "schema");
        if (r.Id is null || !UuidV4Pattern().IsMatch(r.Id)) return Bad("id");
        if (r.Action != UpdateAction) return Bad("action");
        if (!ReleaseOffers.IsVersionString(r.FromVersion)) return Bad("fromVersion");
        if (!ReleaseOffers.TryParseChannelName(r.TargetChannel, out var channel)) return Bad("targetChannel");
        // The shape of the target (three or five segments) must be the one of its channel.
        if (!ReleaseOffers.IsVersionString(r.TargetVersion, channel)) return Bad("targetVersion");
        if (r.FromVersion == r.TargetVersion) return Bad("targetVersion");
        if (r.RequestedAt.Kind != DateTimeKind.Utc) return Bad("requestedAt");
        if (r.RequestedBy is null) return new ProtocolError(ProtocolErrorCodes.Missing, "requestedBy");
        if (r.RequestedBy.UserId < 1) return Bad("requestedBy.userId");
        if (r.RequestedBy.UserName is not { Length: > 0 and <= MaxUserNameLength } name || !IsPlainText(name, allowLineBreaks: false))
            return Bad("requestedBy.userName");
        return null;
    }

    public static ProtocolError? Validate(UpdateRunStatus s)
    {
        if (s.Schema < OldestStatusSchema || s.Schema > Version) return new ProtocolError(ProtocolErrorCodes.SchemaUnsupported, "schema");
        if (s.State is null || !RunStates.InFile.Contains(s.State)) return Bad("state");
        var idle = s.State == RunStates.Idle;

        if (s.RunId is not null && !UuidV4Pattern().IsMatch(s.RunId)) return Bad("runId");
        if (s.RunId is null && !idle) return new ProtocolError(ProtocolErrorCodes.Missing, "runId");
        if (s.Step is not null && !StepIds.All.Contains(s.Step)) return Bad("step");
        if (s.StepCount is < 0 or > MaxSteps) return Bad("stepCount");
        if (s.StepIndex < 0 || s.StepIndex > s.StepCount) return Bad("stepIndex");
        if (s.Progress is < 0 or > 100) return Bad("progress");

        if (s.Steps is null) return new ProtocolError(ProtocolErrorCodes.Missing, "steps");
        if (s.Steps.Count > MaxSteps) return Bad("steps");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < s.Steps.Count; i++)
        {
            var step = s.Steps[i];
            if (step is null || step.Id is null || !StepIds.All.Contains(step.Id) || !seen.Add(step.Id)) return Bad($"steps[{i}].id");
            if (step.State is null || !StepStates.All.Contains(step.State)) return Bad($"steps[{i}].state");
            if (step.StartedAt is { Kind: not DateTimeKind.Utc }) return Bad($"steps[{i}].startedAt");
            if (step.EndedAt is { Kind: not DateTimeKind.Utc }) return Bad($"steps[{i}].endedAt");
        }

        if (s.FromVersion is not null && !ReleaseOffers.IsVersionString(s.FromVersion)) return Bad("fromVersion");
        if (s.TargetVersion is not null && !ReleaseOffers.IsVersionString(s.TargetVersion)) return Bad("targetVersion");
        if (s.TargetDigest is not null && !DigestPattern().IsMatch(s.TargetDigest)) return Bad("targetDigest");
        if (s.ImageId is not null && !DigestPattern().IsMatch(s.ImageId)) return Bad("imageId");
        if (s.BackupFile is not null && !IsFileName(s.BackupFile)) return Bad("backupFile");

        if (s.UpdatedAt.Kind != DateTimeKind.Utc) return Bad("updatedAt");
        if (s.StartedAt is { Kind: not DateTimeKind.Utc }) return Bad("startedAt");
        if (s.FinishedAt is { Kind: not DateTimeKind.Utc }) return Bad("finishedAt");
        if (!idle)
        {
            if (s.FromVersion is null) return new ProtocolError(ProtocolErrorCodes.Missing, "fromVersion");
            if (s.TargetVersion is null) return new ProtocolError(ProtocolErrorCodes.Missing, "targetVersion");
            if (s.StartedAt is null) return new ProtocolError(ProtocolErrorCodes.Missing, "startedAt");
        }

        // A run that ended says when, and fails with a reason unless it succeeded; a run that has not
        // ended has neither.
        var terminal = RunStates.IsTerminal(s.State);
        if (terminal && s.FinishedAt is null) return new ProtocolError(ProtocolErrorCodes.Missing, "finishedAt");
        if (!terminal && s.FinishedAt is not null) return Bad("finishedAt");
        if (RunStates.NeedsError(s.State) && s.Error is null) return new ProtocolError(ProtocolErrorCodes.Missing, "error");
        if (!RunStates.NeedsError(s.State) && s.Error is not null) return Bad("error");

        return s.Error is null ? null : Validate(s.Error);
    }

    private static ProtocolError? Validate(UpdateRunError e)
    {
        if (e.Code is null || !ErrorCodePattern().IsMatch(e.Code)) return Bad("error.code");
        if (e.Params is { } ps)
        {
            if (ps.Count > MaxParams) return Bad("error.params");
            for (var i = 0; i < ps.Count; i++)
                if (ps[i] is not { Length: <= MaxParamChars } p || !IsPlainText(p, allowLineBreaks: false)) return Bad($"error.params[{i}]");

            // A location that is present must be one the app has a text for. (A missing one is accepted: the
            // app then shows its text for older updaters.)
            if (e.Code == DiskSpaceCode && ps.Count >= 3 && !DiskLocations.IsKnown(ps[2])) return Bad("error.params[2]");
            if (e.Code == DiskUnmeasurableCode && ps.Count >= 1 && !DiskLocations.IsKnown(ps[0])) return Bad("error.params[0]");
        }
        if (e.Detail is not null && (e.Detail.Length > MaxErrorDetailChars || !IsPlainText(e.Detail, allowLineBreaks: true))) return Bad("error.detail");
        if (e.LogFile is not null && !IsFileName(e.LogFile)) return Bad("error.logFile");
        return null;
    }

    public static ProtocolError? Validate(UpdaterHeartbeat h)
    {
        if (h.Schema != Version) return new ProtocolError(ProtocolErrorCodes.SchemaUnsupported, "schema");
        if (h.Protocol != Version) return new ProtocolError(ProtocolErrorCodes.ProtocolMismatch, "protocol");
        if (!ReleaseOffers.IsVersionString(h.Version)) return Bad("version");
        if (h.HeartbeatAt.Kind != DateTimeKind.Utc) return Bad("heartbeatAt");
        if (h.Project is null || !ComposeNamePattern().IsMatch(h.Project)) return Bad("project");
        if (h.Service is null || !ComposeNamePattern().IsMatch(h.Service)) return Bad("service");
        if (!ReleaseOffers.TryChannelOfImageTag(h.ChannelTag, out _)) return Bad("channelTag");
        if (h.NotReadyCode is not null && !ErrorCodePattern().IsMatch(h.NotReadyCode)) return Bad("notReadyCode");
        return null;
    }

    // ── Writing ───────────────────────────────────────────────

    // Each writer validates first and refuses to produce a file the readers would turn away, so a bug on
    // the writing side shows up there and not as a silent "updater not responding" later.
    public static byte[] Serialize(UpdateRequest request) =>
        Write(request, Validate(request), Info<UpdateRequest>(), MaxRequestBytes);

    public static byte[] Serialize(UpdateRunStatus status) =>
        Write(status, Validate(status), Info<UpdateRunStatus>(), MaxStatusBytes);

    public static byte[] Serialize(UpdaterHeartbeat heartbeat) =>
        Write(heartbeat, Validate(heartbeat), Info<UpdaterHeartbeat>(), MaxHeartbeatBytes);

    private static byte[] Write<T>(T value, ProtocolError? invalid, JsonTypeInfo<T> info, int max)
    {
        if (invalid is not null) throw new ArgumentException($"The {typeof(T).Name} is not valid: {invalid}.", nameof(value));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, info);
        if (bytes.Length > max) throw new ArgumentException($"The {typeof(T).Name} is larger than {max} bytes.", nameof(value));
        return bytes;
    }

    // ── Rules around the files ────────────────────────────────

    // A fresh request id: UUID v4, lower case.
    public static string NewRequestId() => Guid.NewGuid().ToString("D");

    public static bool IsRequestId(string? id) => id is not null && UuidV4Pattern().IsMatch(id);

    // The requester's name as it goes into the file: control and format characters replaced by a space,
    // cut to the limit without splitting a surrogate pair. Never empty, so the reader accepts it.
    public static string SanitizeUserName(string? name)
    {
        var sb = new StringBuilder();
        var text = name ?? "";
        for (var i = 0; i < text.Length && sb.Length < MaxUserNameLength; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                if (sb.Length + 2 > MaxUserNameLength) break;
                var rune = new Rune(c, text[i + 1]);
                sb.Append(IsSafeRune(rune, allowLineBreaks: false) ? rune.ToString() : " ");
                i++;
            }
            else if (char.IsSurrogate(c)) sb.Append(' ');
            else sb.Append(IsSafeRune(new Rune(c), allowLineBreaks: false) ? c : ' ');
        }
        var result = sb.ToString().Trim();
        return result.Length == 0 ? "?" : result;
    }

    // The replay rule: a request older than RequestMaxAge or dated more than RequestMaxFuture ahead of
    // now is refused. `now` is passed in, so a fake clock can test it.
    public static ProtocolError? CheckFreshness(UpdateRequest request, DateTime nowUtc)
    {
        var age = nowUtc - request.RequestedAt;
        if (age > RequestMaxAge) return new ProtocolError(ProtocolErrorCodes.Expired, "requestedAt");
        if (-age > RequestMaxFuture) return new ProtocolError(ProtocolErrorCodes.Future, "requestedAt");
        return null;
    }

    // Present = younger than HeartbeatMaxAge (and not dated further ahead than the clock tolerance).
    public static bool IsFresh(DateTime heartbeatAtUtc, DateTime nowUtc)
    {
        var age = nowUtc - heartbeatAtUtc;
        return age < HeartbeatMaxAge && -age <= RequestMaxFuture;
    }

    public static bool IsFresh(UpdaterHeartbeat heartbeat, DateTime nowUtc) => IsFresh(heartbeat.HeartbeatAt, nowUtc);

    // ── Helpers ───────────────────────────────────────────────

    internal static bool IsFileName(string name) => FileNamePattern().IsMatch(name) && !name.Contains("..", StringComparison.Ordinal);

    // Plain text for logs and the UI: well-formed UTF-16, no control characters (line breaks and tabs
    // only where allowed), no format characters (bidi overrides, zero-width), no line or paragraph
    // separators.
    internal static bool IsPlainText(string text, bool allowLineBreaks)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) return false;
                if (!IsSafeRune(new Rune(c, text[i + 1]), allowLineBreaks)) return false;
                i++;
            }
            else if (char.IsLowSurrogate(c)) return false;
            else if (!IsSafeRune(new Rune(c), allowLineBreaks)) return false;
        }
        return true;
    }

    private static bool IsSafeRune(Rune rune, bool allowLineBreaks)
    {
        if (allowLineBreaks && rune.Value is '\n' or '\r' or '\t') return true;
        return Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);
    }

    internal static bool TryParseTimestamp(string? text, out DateTime utc)
    {
        utc = default;
        return text is not null && TimestampPattern().IsMatch(text) &&
               DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc) &&
               utc.Kind == DateTimeKind.Utc;
    }

    internal static string FormatTimestamp(DateTime utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}

// "2026-12-01T14:05:09Z": UTC with the Z, optional fraction on reading, whole seconds on writing. An
// offset ("+02:00"), a missing Z or any other layout is refused.
internal sealed class UtcTimestampConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || !UpdateProtocol.TryParseTimestamp(reader.GetString(), out var utc))
            throw new JsonException("Not a UTC time stamp.");
        return utc;
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(UpdateProtocol.FormatTimestamp(value));
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    PropertyNameCaseInsensitive = false,
    NumberHandling = JsonNumberHandling.Strict,
    WriteIndented = false)]
[JsonSerializable(typeof(UpdateRequest))]
[JsonSerializable(typeof(UpdateRunStatus))]
[JsonSerializable(typeof(UpdaterHeartbeat))]
internal sealed partial class UpdateProtocolJsonContext : JsonSerializerContext;
