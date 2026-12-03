using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Klarix.Updater.Docker;

namespace Klarix.Updater.Database;

// Where the helper container finds the app's data and the updater's backups, read from the two running containers:
//   - the data folder: the mount of the app container at DATA_PATH (the app's own setting, default /data), a named or
//     anonymous volume or a bind mount; the helper sees it at /data;
//   - the backup folder: the mount of the updater's own container at /backups; the helper sees it at /backups;
//   - the user: the app's PUID:PGID (default 99:100, as the app's entrypoint), so new files in the data folder belong to the
//     app and the updater (which runs with the same values) can manage the backups;
//   - the image: the updater's own image (it holds the "db" command).
// The mount values become one "--mount" argument each, so everything that ends up in them is checked here and again when
// they are read back from the rollback record (IsMount).
public static partial class DataMounts
{
    public const string HelperDataDir = "/data";
    public const string HelperBackupDir = "/backups";
    public const string DefaultAppDataDir = "/data";
    public const string DefaultUser = "99:100";

    public static DataStoreTarget Resolve(ComposeContext compose, UpdaterOptions o)
    {
        var appData = compose.App.Environment.GetValueOrDefault("DATA_PATH") is { Length: > 0 } configured ? configured.Trim() : DefaultAppDataDir;
        var data = Find(compose.App.Mounts, appData)
                   ?? throw new DatabaseException("data_mount_missing",
                       $"The app container has no volume or bind mount at its data folder {appData}; its data would not survive a recreate.");
        var dataMount = MountValue(data, HelperDataDir)
                        ?? throw new DatabaseException("data_mount_unsupported",
                            $"The mount of the data folder ({data.Type} {data.Name ?? data.Source ?? "-"}) cannot be handed to a helper container.");

        var backups = Find(compose.Self.Mounts, o.BackupDir)
                      ?? throw new DatabaseException("backups_mount_missing",
                          $"The updater container has no volume or bind mount at {o.BackupDir}.");
        var backupsMount = MountValue(backups, HelperBackupDir)
                           ?? throw new DatabaseException("backups_mount_unsupported",
                               $"The mount of the backup folder ({backups.Type} {backups.Name ?? backups.Source ?? "-"}) cannot be handed to a helper container.");

        var user = UserOf(compose.App.Environment)
                   ?? throw new DatabaseException("app_user_invalid", "PUID and PGID of the app must be numbers other than 0.");
        if (!ImagePattern().IsMatch(compose.Self.ImageId))
            throw new DatabaseException("helper_image_unknown", "The updater's own container reports no image ID.");
        return new DataStoreTarget(compose.Project, compose.Self.ImageId, user, dataMount, backupsMount);
    }

    private static MountInfo? Find(IReadOnlyList<MountInfo> mounts, string destination)
    {
        var wanted = destination.TrimEnd('/');
        return mounts.FirstOrDefault(m => m.Type is "volume" or "bind" && m.Destination.TrimEnd('/') == wanted);
    }

    // "type=volume,src=<name>,dst=<dst>" or "type=bind,src=<host path>,dst=<dst>"; null for anything that cannot be written as
    // one --mount value without quoting (a comma or a quote would split or end the value).
    internal static string? MountValue(MountInfo m, string destination) => m.Type switch
    {
        "volume" when m.Name is { } name && VolumeName().IsMatch(name) => "type=volume,src=" + name + ",dst=" + destination,
        "bind" when m.Source is { } source && IsHostPath(source) => "type=bind,src=" + source + ",dst=" + destination,
        _ => null,
    };

    // A mount value as this class writes it, for the given destination (the rollback record is read back through this).
    public static bool IsMount(string? value, string destination)
    {
        if (value is null) return false;
        if (value.StartsWith("type=volume,src=", StringComparison.Ordinal) && value.EndsWith(",dst=" + destination, StringComparison.Ordinal))
            return VolumeName().IsMatch(value["type=volume,src=".Length..^(",dst=".Length + destination.Length)]);
        if (value.StartsWith("type=bind,src=", StringComparison.Ordinal) && value.EndsWith(",dst=" + destination, StringComparison.Ordinal))
            return IsHostPath(value["type=bind,src=".Length..^(",dst=".Length + destination.Length)]);
        return false;
    }

    // An absolute host path as the Docker daemon reports it (Linux, or a drive path of Docker Desktop for Windows), without
    // a path walk and without characters that would end or split a --mount value.
    internal static bool IsHostPath(string path) =>
        path.Length is > 1 and <= 4096
        && (path.StartsWith('/') || DrivePath().IsMatch(path))
        && !path.Any(c => c is ',' or '"' or '\'' || char.IsControl(c))
        && !path.Replace('\\', '/').Split('/').Contains("..");

    // PUID:PGID of the app (its entrypoint's defaults when unset). 0 is refused, as the app's entrypoint refuses it.
    public static string? UserOf(IReadOnlyDictionary<string, string> environment)
    {
        static string? Id(string? value, string fallback)
        {
            var v = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
            return v.Length is > 0 and <= 10 && v.All(char.IsAsciiDigit) && v.TrimStart('0').Length > 0 ? v : null;
        }
        var parts = DefaultUser.Split(':');
        var uid = Id(environment.GetValueOrDefault("PUID"), parts[0]);
        var gid = Id(environment.GetValueOrDefault("PGID"), parts[1]);
        return uid is null || gid is null ? null : uid + ":" + gid;
    }

    public static bool IsUser(string? value) =>
        value is not null && value.Split(':') is [var uid, var gid]
        && UserOf(new Dictionary<string, string> { ["PUID"] = uid, ["PGID"] = gid }) == value;

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,254}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VolumeName();

    [GeneratedRegex(@"\A[A-Za-z]:[\\/]", RegexOptions.CultureInvariant)]
    private static partial Regex DrivePath();

    [GeneratedRegex(@"\Asha256:[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    public static partial Regex ImagePattern();
}
