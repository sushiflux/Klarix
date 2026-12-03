namespace Klarix.Api.Data.Sqlite;

// Files of the database (the database itself, its backups, the marker) are readable by the app's own user only: created
// with mode 600 on Linux, so they are never briefly world-readable. On Windows the data folder's permissions apply.
public static class SecureFiles
{
    public const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    public const UnixFileMode OwnerOnlyFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Creates a new, empty file (SQLite treats a zero-length file as an empty database). Fails if it exists.</summary>
    public static void CreateEmpty(string path)
    {
        using var _ = Open(path, FileMode.CreateNew);
    }

    public static FileStream Open(string path, FileMode mode)
    {
        var options = new FileStreamOptions { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.None };
        // The create mode only applies to a call that may create the file; on Linux .NET refuses it together with Open or Truncate.
        if (!OperatingSystem.IsWindows() && mode is FileMode.CreateNew or FileMode.Create or FileMode.OpenOrCreate) options.UnixCreateMode = OwnerOnly;
        return new FileStream(path, options);
    }

    public static void CreateFolder(string path)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, OwnerOnlyFolder);
    }

    /// <summary>Forces a file's content to the disk (after SQLite closed it, before it is renamed into place).</summary>
    public static void FlushToDisk(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Writes a small file atomically: temp file (mode 600), flush to disk, rename over the target.</summary>
    public static async Task WriteAtomicAsync(string path, string content, CancellationToken cancellationToken = default)
    {
        var temp = path + ".tmp";
        if (File.Exists(temp)) File.Delete(temp);
        await using (var stream = Open(temp, FileMode.CreateNew))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(content);
            await stream.WriteAsync(bytes, cancellationToken);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Deletes the given files, ignoring those that do not exist; returns the names of the deleted ones.</summary>
    public static List<string> DeleteExisting(params string[] paths)
    {
        var deleted = new List<string>();
        foreach (var path in paths)
        {
            if (!File.Exists(path)) continue;
            File.Delete(path);
            deleted.Add(Path.GetFileName(path));
        }
        return deleted;
    }
}
