using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Run;

// /state/runs/<id>/rollback.json: everything a rollback needs, written before the app is stopped and
// updated at every phase change, so that an updater that was killed in the middle can put the old state
// back after its restart. Private to the updater (/state), still validated when read,
// because its values become docker arguments (the mounts, user and image of the helper container).
//
// Schema 2 (protocol 2, SQLite): the helper container's mounts, user and image take the place of the PostgreSQL database
// names of schema 1. A schema-1 record is left by an updater of protocol 1 that stopped in the middle of a run and was then
// replaced by hand; this updater cannot act on a PostgreSQL installation, so the recovery hands such a run to the
// operator (LegacyRollback) and touches nothing.
public sealed record RollbackState(
    int Schema,
    string RunId,
    string Phase,
    string Project,
    string AppService,
    string ProjectDirectory,
    IReadOnlyList<string> ComposeFiles,
    string ImageRepository,
    string ChannelTag,
    string OldImageId,
    string? NewImageId,
    string OldContainerId,
    string DataMount,               // --mount value of the app's data folder at /data (DataMounts)
    string BackupsMount,            // --mount value of the updater's backup folder at /backups
    string HelperUser,              // PUID:PGID of the app
    string HelperImage,             // the updater image the helper runs (sha256:...)
    string? BackupFile,
    string FromVersion,
    string TargetVersion,
    string TargetChannel,
    string? RunningChannel,
    IReadOnlyList<string>? MigrationsBefore,
    string? SchemaHashBefore,
    DateTime StartedAt)
{
    public const int CurrentSchema = 2;

    public DataStoreTarget DataTarget() => new(Project, HelperImage, HelperUser, DataMount, BackupsMount);

    // The suffix of klarix.db.failed-<stamp>: the run's start, so every repetition of the restore uses the same name.
    public string FailedStamp() => StartedAt.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
}

// The few facts of a schema-1 record (PostgreSQL) the hand-off reports. Every value has been checked against its pattern;
// a value that does not match is null.
public sealed record LegacyRollback(
    string RunId, string? Phase, string? FromVersion, string? TargetVersion, DateTime? StartedAt, string? Database,
    string? BackupFile, string? ImageRepository, string? OldImageId);

public static partial class RollbackPhases
{
    public const string Stopping = "stopping";     // the app is being stopped; database untouched
    public const string Stopped = "stopped";       // the app is stopped; backup not yet verified
    public const string Verified = "verified";     // backup copied and verified; klarix.db untouched
    public const string Starting = "starting";     // retag and recreate began: from here klarix.db is restored on the way back
    public const string Started = "started";       // the new container runs; health check
    public const string Cleanup = "cleanup";       // the update succeeded; only cleanup is left

    public static bool DatabaseMayHaveChanged(string phase) => phase is Starting or Started;
}

public static partial class RollbackStore
{
    public const string FileName = "rollback.json";
    private const int MaxBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = UpdaterJsonContext.Default,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8,
    };

    [GeneratedRegex(@"\Asha256:[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    internal static partial Regex ImageIdPattern();

    [GeneratedRegex(@"\A[0-9a-f]{12,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerIdPattern();

    public static string PathOf(UpdaterOptions options, string runId) => Path.Combine(options.RunsDir, runId, FileName);

    public static void Write(IFileSystem fs, UpdaterOptions options, RollbackState state)
    {
        if (Validate(state, options) is { } problem) throw new ArgumentException("Invalid rollback state: " + problem);
        fs.WriteAtomic(PathOf(options, state.RunId), JsonSerializer.SerializeToUtf8Bytes(state, UpdaterJsonContext.Default.RollbackState));
    }

    public static RollbackState? Read(IFileSystem fs, UpdaterOptions options, string runId, out string? problem)
    {
        problem = null;
        var path = PathOf(options, runId);
        if (!fs.FileExists(path)) return null;
        try
        {
            var bytes = fs.ReadAllBytes(path, MaxBytes);
            if (SchemaOf(bytes) is { } schema && schema != RollbackState.CurrentSchema)
            {
                problem = schema == 1 ? LegacySchema : "schema";
                return null;
            }
            var state = JsonSerializer.Deserialize(bytes, (System.Text.Json.Serialization.Metadata.JsonTypeInfo<RollbackState>)Options.GetTypeInfo(typeof(RollbackState)));
            if (state is null) { problem = "empty"; return null; }
            problem = Validate(state, options);
            return problem is null ? state : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            problem = ex.GetType().Name;
            return null;
        }
    }

    // The problem Read reports for a record of protocol 1 (PostgreSQL).
    public const string LegacySchema = "legacy_schema_1";

    private static int? SchemaOf(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("schema", out var v) && v.TryGetInt32(out var n) ? n : null;
        }
        catch (JsonException) { return null; }
    }

    // The record of protocol 1, read leniently for the hand-off: only what can be shown, each value checked.
    public static LegacyRollback? ReadLegacy(IFileSystem fs, UpdaterOptions options, string runId)
    {
        var path = PathOf(options, runId);
        try
        {
            if (!fs.FileExists(path)) return null;
            using var doc = JsonDocument.Parse(fs.ReadAllBytes(path, MaxBytes), new JsonDocumentOptions { MaxDepth = 8 });
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            string? Str(string name, Func<string, bool> ok) =>
                r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s && ok(s) ? s : null;
            DateTime? started = r.TryGetProperty("startedAt", out var t) && t.ValueKind == JsonValueKind.String && t.TryGetDateTime(out var d) ? d.ToUniversalTime() : null;
            return new LegacyRollback(
                runId,
                Str("phase", p => p is RollbackPhases.Stopping or RollbackPhases.Stopped or RollbackPhases.Verified or RollbackPhases.Starting
                    or RollbackPhases.Started or RollbackPhases.Cleanup),
                Str("fromVersion", v => ReleaseOffers.IsVersionString(v)),
                Str("targetVersion", v => ReleaseOffers.IsVersionString(v)),
                started,
                Str("database", LegacyDatabaseName().IsMatch),
                Str("backupFile", BackupNames.Legacy().IsMatch),
                Str("imageRepository", v => v == options.ImageRepository),
                Str("oldImageId", ImageIdPattern().IsMatch));
        }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyDatabaseName();

    internal static string? Validate(RollbackState s, UpdaterOptions options)
    {
        if (s.Schema != RollbackState.CurrentSchema) return "schema";
        if (!UpdateProtocol.IsRequestId(s.RunId)) return "runId";
        if (s.Phase is not (RollbackPhases.Stopping or RollbackPhases.Stopped or RollbackPhases.Verified or RollbackPhases.Starting
            or RollbackPhases.Started or RollbackPhases.Cleanup)) return "phase";
        if (!UpdaterOptions.ServiceNamePattern().IsMatch(s.Project ?? "")) return "project";
        if (s.AppService != options.AppService) return "appService";
        if (s.ProjectDirectory != options.ProjectDir) return "projectDirectory";
        if (s.ComposeFiles is null || s.ComposeFiles.Count == 0 ||
            s.ComposeFiles.Any(f => f is null || !f.StartsWith(options.ProjectDir + "/", StringComparison.Ordinal) || f.Contains("/../", StringComparison.Ordinal)))
            return "composeFiles";
        if (s.ImageRepository != options.ImageRepository) return "imageRepository";
        if (!ReleaseOffers.TryChannelOfImageTag(s.ChannelTag, out _)) return "channelTag";
        if (!ImageIdPattern().IsMatch(s.OldImageId ?? "")) return "oldImageId";
        if (s.NewImageId is not null && !ImageIdPattern().IsMatch(s.NewImageId)) return "newImageId";
        if (!ContainerIdPattern().IsMatch(s.OldContainerId ?? "")) return "oldContainerId";
        if (!DataMounts.IsMount(s.DataMount, DataMounts.HelperDataDir)) return "dataMount";
        if (!DataMounts.IsMount(s.BackupsMount, DataMounts.HelperBackupDir)) return "backupsMount";
        if (!DataMounts.IsUser(s.HelperUser)) return "helperUser";
        if (!ImageIdPattern().IsMatch(s.HelperImage ?? "")) return "helperImage";
        if (s.BackupFile is not null && !BackupNames.IsCurrent(s.BackupFile)) return "backupFile";
        if (!ReleaseOffers.IsVersionString(s.FromVersion) || !ReleaseOffers.IsVersionString(s.TargetVersion)) return "versions";
        if (!ReleaseOffers.TryParseChannelName(s.TargetChannel, out _)) return "targetChannel";
        if (s.RunningChannel is not null && !ReleaseOffers.TryParseChannelName(s.RunningChannel, out _)) return "runningChannel";
        return null;
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    WriteIndented = true)]
[JsonSerializable(typeof(RollbackState))]
internal sealed partial class UpdaterJsonContext : JsonSerializerContext;
