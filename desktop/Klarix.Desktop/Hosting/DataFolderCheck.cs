using System.Security.Principal;

namespace Klarix.Desktop.Hosting;

/// <summary>A data folder the program does not start on: the folder as the user named it and the first thing in it that speaks against it.</summary>
/// <param name="AboutFolder">What was found is the folder itself, not something in it.</param>
internal sealed record DataFolderRefusal(string Folder, DataFolderProtection.Foreign Found, bool AboutFolder)
{
    /// <summary>The technical text for the folded part of the dialog and the copied report.</summary>
    public string Details => string.Join(Environment.NewLine, new[]
    {
        $"{DesktopPaths.DataDirectoryVariable}: {Folder}",
        $"Entry: {Found.Path}",
        $"Reason: {Found.Kind}",
        Found.Cause is null ? null : $"Cause: {Found.Cause}",
    }.Where(line => line is not null));
}

/// <summary>
/// Refuses a data folder named by <c>KLARIX_DESKTOP_DATA_DIR</c> that is not Klarix's alone. Next to foreign files the folder itself cannot be protected
/// (<see cref="DataFolderProtection"/>), and what the database engine creates there would be open to others for a while. Runs before the log, the
/// protection and the server, and only reads: a refused folder stays exactly as it is. The standard folder and the development folder are never refused.
/// </summary>
internal static class DataFolderCheck
{
    // A virus scanner or a closing program may leave a file for a moment: only what is still there after these looks counts
    private const int Looks = 3;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    /// <summary>The refusal for this process, null when the program may start.</summary>
    public static DataFolderRefusal? Run()
    {
        if (DesktopPaths.DataDirectoryOverride() is not { } named) return null;
        var standard = DesktopPaths.StandardDataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        var development = DesktopPaths.FindRepositoryRoot() is { } repository ? DesktopPaths.DevelopmentDataDirectory(repository) : null;
        return Check(named, development is null ? [standard] : [standard, development]);
    }

    /// <param name="neverRefused">The standard folder and, in a source checkout, the development folder.</param>
    /// <param name="ownerOf">Who owns a file or folder; replaceable in tests, like <paramref name="keepsRights"/> (does the drive keep Windows rights).</param>
    internal static DataFolderRefusal? Check(string folder, IReadOnlyList<string> neverRefused, Func<FileSystemInfo, SecurityIdentifier?>? ownerOf = null, Func<string, bool>? keepsRights = null)
    {
        if (neverRefused.Any(known => DataFolderProtection.SameRealFolder(folder, known))) return null;
        for (var look = 1; ; look++)
        {
            if (Look(folder, ownerOf ?? DataFolderProtection.Owner, keepsRights ?? DataFolderProtection.KeepsRights) is not { } found) return null;
            if (look == Looks) return new DataFolderRefusal(folder, found, AboutFolder: DataFolderProtection.SameRealFolder(folder, found.Path));
            Thread.Sleep(Pause);
        }
    }

    private static DataFolderProtection.Foreign? Look(string folder, Func<FileSystemInfo, SecurityIdentifier?> ownerOf, Func<string, bool> keepsRights)
    {
        // Missing: it will be created. A file under that name: EnsureWritable reports it.
        if (!Directory.Exists(folder)) return null;
        try
        {
            var root = DataFolderProtection.RealFolder(folder);
            var drive = Path.GetPathRoot(root)!;
            // Without Windows rights every owner is a made-up one, and a share or a stick may well be Klarix's alone: there only the names count
            var rights = keepsRights(drive);
            if (rights && DataFolderProtection.SameFolder(root, drive)) return new DataFolderProtection.Foreign(drive, DataFolderProtection.ForeignKind.DriveRoot);
            return new DataFolderProtection.FolderContents(root, checkNames: true, checkOwners: rights, ownerOf).FirstForeign(root);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new DataFolderProtection.Foreign(folder, DataFolderProtection.ForeignKind.Unreadable, ex.Message);
        }
    }
}
