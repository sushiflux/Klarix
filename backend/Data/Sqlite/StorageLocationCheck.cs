namespace Klarix.Api.Data.Sqlite;

// SQLite needs a local disk: its locking does not work reliably on network file systems, and the FUSE layer of Unraid's
// /mnt/user (shfs) is a known source of trouble. Klarix does not refuse to start there (the operator may know better), but it
// says so once per start and on the admin page (db-stats "storageWarning"). Linux only; on Windows the check is skipped.
public sealed class StorageLocationCheck
{
    public const string MountInfoPath = "/proc/self/mountinfo";

    /// <summary>The file system type of a risky location found by the last <see cref="Run"/>, otherwise null.</summary>
    public string? FileSystemType { get; private set; }

    public string? Run(string dataRoot, string? mountInfo = null)
    {
        if (mountInfo is null)
        {
            if (OperatingSystem.IsWindows() || !File.Exists(MountInfoPath)) return FileSystemType = null;
            try { mountInfo = File.ReadAllText(MountInfoPath); }
            catch (IOException) { return FileSystemType = null; }
            catch (UnauthorizedAccessException) { return FileSystemType = null; }
        }
        return FileSystemType = RiskyFileSystemOf(dataRoot, mountInfo);
    }

    /// <summary>
    /// The type of the file system that holds <paramref name="path"/> according to a mountinfo text, when it is a network or
    /// FUSE file system (fuse.*, nfs*, cifs, smb*, 9p); null for a local one or when nothing matches.
    /// </summary>
    public static string? RiskyFileSystemOf(string path, string mountInfo)
    {
        var target = path.Replace('\\', '/').TrimEnd('/');
        if (target.Length == 0) target = "/";

        string? bestMount = null;
        string? bestType = null;
        foreach (var line in mountInfo.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            // <id> <parent> <major:minor> <root> <mount point> <options> [optional fields...] - <fs type> <source> <super options>
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var separator = Array.IndexOf(fields, "-");
            if (fields.Length < 5 || separator < 5 || separator + 1 >= fields.Length) continue;
            var mountPoint = Unescape(fields[4]);
            if (!Contains(mountPoint, target)) continue;
            // The longest matching mount point is the one the path lives on; later lines win on a tie (mounted over).
            if (bestMount is null || mountPoint.Length >= bestMount.Length)
            {
                bestMount = mountPoint;
                bestType = fields[separator + 1];
            }
        }
        return bestType is not null && IsRisky(bestType) ? bestType : null;
    }

    private static bool IsRisky(string type) =>
        type.StartsWith("fuse.", StringComparison.Ordinal) ||
        type.StartsWith("nfs", StringComparison.Ordinal) ||
        type == "cifs" ||
        type.StartsWith("smb", StringComparison.Ordinal) ||
        type == "9p";

    private static bool Contains(string mountPoint, string path) =>
        mountPoint == "/" || path == mountPoint || path.StartsWith(mountPoint + "/", StringComparison.Ordinal);

    // mountinfo writes space, tab, newline and backslash in paths as octal escapes (\040 and so on).
    private static string Unescape(string value)
    {
        if (!value.Contains('\\')) return value;
        var result = new System.Text.StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && IsOctal(value, i + 1) && IsOctal(value, i + 2) && IsOctal(value, i + 3))
            {
                result.Append((char)Convert.ToInt32(value.Substring(i + 1, 3), 8));
                i += 3;
            }
            else result.Append(value[i]);
        }
        return result.ToString();
    }

    private static bool IsOctal(string value, int index) => index < value.Length && value[index] is >= '0' and <= '7';
}
