using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Klarix.Api.Versioning;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Run;

// /state/runs/<id>/rollback.json: everything a rollback needs, written before the app is stopped and
// updated at every phase change, so that an updater that was killed in the middle can put the old state
// back after its restart. Private to the updater (/state), still validated when read,
// because its values become docker and SQL arguments.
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
    string Database,
    string RollbackDatabase,
    string? BackupFile,
    string FromVersion,
    string TargetVersion,
    string TargetChannel,
    string? RunningChannel,
    IReadOnlyList<string>? MigrationsBefore,
    string? SchemaHashBefore,
    DateTime StartedAt);

public static partial class RollbackPhases
{
    public const string Stopping = "stopping";     // the app is being stopped; database untouched
    public const string Stopped = "stopped";       // the app is stopped; dump not yet verified
    public const string Verified = "verified";     // dump and <db>_rollback verified; database untouched
    public const string Starting = "starting";     // retag and recreate began: from here the database is swapped back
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
            var state = JsonSerializer.Deserialize(fs.ReadAllBytes(path, MaxBytes), (System.Text.Json.Serialization.Metadata.JsonTypeInfo<RollbackState>)Options.GetTypeInfo(typeof(RollbackState)));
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

    internal static string? Validate(RollbackState s, UpdaterOptions options)
    {
        if (s.Schema != 1) return "schema";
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
        if (s.Database != options.Database || s.RollbackDatabase != options.RollbackDatabase) return "database";
        if (s.BackupFile is not null && !IsBackupFileName(s.BackupFile)) return "backupFile";
        if (!ReleaseOffers.IsVersionString(s.FromVersion) || !ReleaseOffers.IsVersionString(s.TargetVersion)) return "versions";
        if (!ReleaseOffers.TryParseChannelName(s.TargetChannel, out _)) return "targetChannel";
        if (s.RunningChannel is not null && !ReleaseOffers.TryParseChannelName(s.RunningChannel, out _)) return "runningChannel";
        return null;
    }

    // klarix-<from>-to-<target>-<yyyyMMdd-HHmmss>.dump (versions without "v").
    [GeneratedRegex(@"\Aklarix-[0-9.]{5,40}-to-[0-9.]{5,40}-[0-9]{8}-[0-9]{6}\.dump\z", RegexOptions.CultureInvariant)]
    public static partial Regex BackupFilePattern();

    public static bool IsBackupFileName(string name) => BackupFilePattern().IsMatch(name);
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    WriteIndented = true)]
[JsonSerializable(typeof(RollbackState))]
internal sealed partial class UpdaterJsonContext : JsonSerializerContext;
