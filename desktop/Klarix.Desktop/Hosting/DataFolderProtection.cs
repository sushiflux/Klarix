using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Klarix.Api.Data.Sqlite.Backups;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// Keeps other programs and accounts out of the data folder. Two layers, repaired at every start:
/// <list type="bullet">
/// <item>an integrity label (<see cref="IntegrityLabel"/>) on everything but the WebView2 profile, so sandboxed low-integrity processes of the same
/// user can neither read nor change the database, its backups and the keys;</item>
/// <item>for a folder the user chose (<c>KLARIX_DESKTOP_DATA_DIR</c>) or a development run also its own rights: this user, SYSTEM and the administrators, nothing inherited
/// from the parent. The standard folder lies in the user's profile and has those rights already.</item>
/// </list>
/// A folder named by <c>KLARIX_DESKTOP_DATA_DIR</c> that holds something foreign never gets here: <see cref="DataFolderCheck"/> refuses the start before
/// anything is written. The standard folder and the development folder are never refused. When one of them holds something foreign, or something foreign appears in a chosen
/// folder after that check, the folder and every foreign file stay exactly as they are and only Klarix's own files are protected one by one.
/// <see cref="Apply(DesktopPaths, bool)"/> itself never stops the program: what does not work is one warning in the log.
/// </summary>
internal static partial class DataFolderProtection
{
    internal enum Scope
    {
        /// <summary>The folder itself is protected and hands that down to everything in it.</summary>
        WholeFolder,
        /// <summary>The folder holds something foreign: only Klarix's own files and subfolders are protected.</summary>
        OwnFilesOnly,
        /// <summary>The drive keeps no Windows rights (network share, FAT, exFAT) or the folder is missing.</summary>
        Nothing,
    }

    /// <summary>Why a folder is not Klarix's alone.</summary>
    internal enum ForeignKind
    {
        /// <summary>A name Klarix never writes.</summary>
        Name,
        /// <summary>A link or another reparse point: what is behind it is not looked at.</summary>
        Link,
        /// <summary>It belongs to another Windows account, which can give itself access at any time.</summary>
        Owner,
        /// <summary>It could not be looked at.</summary>
        Unreadable,
        /// <summary>The folder is the root of a drive, which Windows uses as well.</summary>
        DriveRoot,
    }

    /// <param name="Cause">The technical cause: Windows' own message, or the SID of the owner.</param>
    internal sealed record Foreign(string Path, ForeignKind Kind, string? Cause = null);

    private const string WebViewFolder = "webview";
    private const string LiteralPrefix = @"\\?\";
    private const string LiteralSharePrefix = @"\\?\UNC\";

    private static readonly SecurityIdentifier Me = WindowsIdentity.GetCurrent().User!;
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    // Everything Klarix writes into its data folder, as a path relative to it. The files of the server: DatabaseLocation, BackupKinds,
    // SetupCodeService and the data protection keys. One name that does not match makes the folder a foreign one, and a chosen folder is then refused at the
    // next start: every new file, also a temporary one a crash can leave behind, has to be added here.
    // Exact on purpose: "Klarix-Invoice.pdf" or a folder "klarix-photos" is the user's own and must keep its rights.
    [GeneratedRegex(
        @"^(klarix[^/]*\.db[^/]*|klarix-database\.json(\.tmp)?|klarix\.lock|setup-code\.txt|\.write-test-\d+\.tmp|(port|program|window|autostart\.test|instance-\d+)\.json(\.tmp)?" +
        @"|keys/((key|revocation)-[^/]+\.xml|[0-9a-f-]{36}\.tmp|klarix-secrets\.dat(\.([0-9a-f]+\.)?tmp)?)" +
        @"|logs/klarix-[^/]+\.log" +
        @"|backups/((auto(/(recent|daily))?|before-migration|manual|before-restore)/)?(klarix[^/]*\.db[^/]*|\.last-content(\.tmp)?))\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnFile();

    [GeneratedRegex(@"^(keys|logs|backups(/(auto(/(recent|daily))?|before-migration|manual|before-restore))?|webview(/EBWebView)?)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnFolder();

    // Written by Windows Explorer without being asked (folder view, thumbnails). They make no folder a foreign one, but they are not Klarix's either.
    [GeneratedRegex(@"^(desktop\.ini|thumbs\.db)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExplorerFile();

    /// <summary>
    /// Protects the data folder before the server opens the database. <paramref name="announce"/> is false for the repetition right after the
    /// server's start, which only has to catch the files the database engine created meanwhile next to foreign ones.
    /// </summary>
    public static Scope Apply(DesktopPaths paths, bool announce = true) =>
        Apply(paths, DesktopPaths.StandardDataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)), announce ? DesktopLog.Warn : _ => { });

    /// <param name="ownerOf">Who owns a file or folder; replaceable in tests, because only an administrator can give a file to another account.</param>
    internal static Scope Apply(DesktopPaths paths, string standardDirectory, Action<string> warn, Func<FileSystemInfo, SecurityIdentifier?>? ownerOf = null)
    {
        try
        {
            Directory.CreateDirectory(paths.DataDirectory);
            // A link to a folder: the rights belong to the folder it leads to
            var root = RealFolder(paths.DataDirectory);
            var drive = Path.GetPathRoot(root)!;
            if (!KeepsRights(drive))
            {
                warn($"Der Datenordner {root} liegt auf einem Netzlaufwerk oder einem Datenträger ohne Windows-Dateirechte (FAT, exFAT). Klarix kann ihn dort nicht vor anderen Konten und Programmen schützen; empfohlen ist ein Ordner auf einem lokalen NTFS-Laufwerk.");
                return Scope.Nothing;
            }

            // A standard folder that was moved away through a link has left the profile, and with it the profile's rights
            var inProfile = SameRealFolder(root, standardDirectory) && new DirectoryInfo(standardDirectory).LinkTarget is null && new DirectoryInfo(Path.GetDirectoryName(standardDirectory)!).LinkTarget is null;
            var run = new Run(root, ownRights: !inProfile, ownerOf ?? Owner);
            // Created now, so next to foreign files they are protected before anything is written into them
            foreach (var folder in new[] { paths.KeysDirectory, paths.BackupDirectory, paths.LogDirectory, paths.WebViewDirectory }) run.Create(folder);
            var foreign = SameFolder(root, drive) ? new Foreign(drive, ForeignKind.DriveRoot) : run.Contents.FirstForeign(root);
            if (foreign is not null && new DirectoryInfo(paths.BackupDirectory).LinkTarget is null)
            {
                // Next to foreign files the backup folder hands nothing down either: each of its subfolders is protected for itself
                foreach (var kind in BackupKinds.All) run.Create(kind.Folder(paths.BackupDirectory));
            }
            run.Protect(root, whole: foreign is null, insideProtected: false);
            if (foreign is not null)
            {
                warn($"Im Datenordner {root} liegt nicht nur Klarix (z. B. {foreign.Path}). Die Rechte des Ordners bleiben deshalb unverändert, geschützt sind nur die Dateien von Klarix; empfohlen ist ein eigener, leerer Ordner.");
            }
            if (run.Failures.Count > 0)
            {
                warn($"Im Datenordner {root} konnten {run.Failures.Count} Dateien oder Ordner nicht geschützt werden, zuerst {run.Failures[0]}");
            }
            return foreign is null ? Scope.WholeFolder : Scope.OwnFilesOnly;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // An unusable folder is reported by the check that follows (EnsureWritable); protection alone never stops the program
            warn($"Der Datenordner {paths.DataDirectory} konnte nicht geschützt werden: {ex.GetType().Name}: {ex.Message}");
            return Scope.Nothing;
        }
    }

    /// <summary>Only a local drive with NTFS or ReFS. On a network share the accounts of this PC may mean nothing to the server: rights set there could lock the user out.</summary>
    internal static bool KeepsRights(string driveRoot)
    {
        // A drive in the literal spelling (\\?\C:\) is still a drive, everything else with two backslashes is a share
        var root = driveRoot.StartsWith(LiteralPrefix, StringComparison.Ordinal) ? driveRoot[LiteralPrefix.Length..] : driveRoot;
        if (root.Length < 2 || root[1] != ':') return false;
        var drive = new DriveInfo(root);
        return drive.DriveType != DriveType.Network && drive.DriveFormat is "NTFS" or "ReFS";
    }

    /// <summary>
    /// The folder as Windows itself names it: a link, a <c>subst</c> drive, a short name or a <c>\\?\</c> spelling anywhere in the path leads to the same
    /// result, so rights, drive and content are always judged at the place the files really go to. Of a missing folder, the existing part is resolved.
    /// </summary>
    internal static string RealFolder(string folder)
    {
        var full = Path.GetFullPath(folder);
        if (Native.FinalPath(full) is { } final) return Path.TrimEndingDirectorySeparator(WithoutPrefix(final));
        if (Path.GetDirectoryName(full) is not { } parent) return full;
        // There, but Windows does not tell: a link to nowhere, or a drive without this feature (some RAM disks)
        if (Directory.Exists(full)) return Path.TrimEndingDirectorySeparator(new DirectoryInfo(full).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? full);
        return Path.Combine(RealFolder(parent), Path.GetFileName(full));
    }

    // Without the prefix Windows drops dots and spaces at the end of a name and would mean another folder: such a path keeps it
    private static string WithoutPrefix(string path)
    {
        var plain = path.StartsWith(LiteralSharePrefix, StringComparison.OrdinalIgnoreCase) ? @"\\" + path[LiteralSharePrefix.Length..]
            : path.StartsWith(LiteralPrefix, StringComparison.Ordinal) ? path[LiteralPrefix.Length..] : path;
        return Path.IsPathFullyQualified(plain) && Path.GetFullPath(plain) == plain ? plain : path;
    }

    /// <summary>The same path, taken by Windows character by character: only so a name that ends with a dot or a space is found.</summary>
    private static string Literal(string path) =>
        path.StartsWith(LiteralPrefix, StringComparison.Ordinal) ? path : path.StartsWith(@"\\", StringComparison.Ordinal) ? LiteralSharePrefix + path[2..] : LiteralPrefix + path;

    /// <summary>Two spellings of the same folder, links included.</summary>
    internal static bool SameRealFolder(string one, string other)
    {
        if (SameFolder(one, other)) return true;
        try { return SameFolder(RealFolder(one), RealFolder(other)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static bool SameFolder(string one, string other) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)), StringComparison.OrdinalIgnoreCase);

    internal static SecurityIdentifier? Owner(FileSystemInfo entry) =>
        (entry is DirectoryInfo folder ? (FileSystemSecurity)folder.GetAccessControl(AccessControlSections.Owner) : ((FileInfo)entry).GetAccessControl(AccessControlSections.Owner))
        .GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;

    private static bool IsUs(IdentityReference account) => account.Equals(Me) || account.Equals(LocalSystem) || account.Equals(Administrators);

    private static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>
    /// What lies in the data folder; only reads. Without <paramref name="checkNames"/> and <paramref name="checkOwners"/> only links count as foreign:
    /// the standard folder is Klarix's by definition and gets no rights of its own.
    /// </summary>
    internal sealed class FolderContents(string root, bool checkNames, bool checkOwners, Func<FileSystemInfo, SecurityIdentifier?> ownerOf)
    {
        /// <summary>The first thing in <paramref name="folder"/> or below that is not Klarix's, null when there is none. An entry that disappears meanwhile does not count.</summary>
        public Foreign? FirstForeign(string folder)
        {
            try
            {
                // Somebody else's folder, e.g. a second Windows account that shares it: its owner must not be shut out
                if (ForeignOwner(new DirectoryInfo(folder)) is { } foreignFolder) return foreignFolder;
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    var foreign = IsLink(entry) ? new Foreign(entry.FullName, ForeignKind.Link)
                        : checkNames && !IsOwn(entry) && !IsFromExplorer(entry) ? new Foreign(entry.FullName, ForeignKind.Name)
                        // A file another account put here under one of our names stays that account's: its owner can always give itself access again
                        : ForeignOwner(entry);
                    if (foreign is not null)
                    {
                        if (IsGone(entry.FullName)) continue;
                        return foreign;
                    }
                    if (entry is DirectoryInfo && !IsWebViewProfile(entry.FullName) && FirstForeign(entry.FullName) is { } deeper) return deeper;
                }
                return null;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return IsGone(folder) ? null : new Foreign(folder, ForeignKind.Unreadable, ex.Message);
            }
        }

        // A name that ends with a dot or a space is never Klarix's: Windows would look at the one without it instead
        public bool IsOwn(FileSystemInfo entry) => entry.Name[^1] is not ('.' or ' ') && (entry is DirectoryInfo ? OwnFolder() : OwnFile()).IsMatch(Path.GetRelativePath(root, entry.FullName).Replace('\\', '/'));

        private static bool IsFromExplorer(FileSystemInfo entry) => entry is FileInfo && ExplorerFile().IsMatch(entry.Name);

        private Foreign? ForeignOwner(FileSystemInfo entry)
        {
            if (!checkOwners) return null;
            try
            {
                var owner = ownerOf(entry);
                if (owner is null) return new Foreign(entry.FullName, ForeignKind.Unreadable);
                return IsUs(owner) ? null : new Foreign(entry.FullName, ForeignKind.Owner, owner.Value);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return IsGone(entry.FullName) ? null : new Foreign(entry.FullName, ForeignKind.Unreadable, ex.Message);
            }
        }

        // The runtime's own tree: thousands of files with names Klarix does not know
        private bool IsWebViewProfile(string path) => SameFolder(path, Path.Combine(root, WebViewFolder, "EBWebView"));

        // Only "not found" means gone: an entry that is there but refuses to be looked at must not pass as harmless
        private static bool IsGone(string path)
        {
            try { File.GetAttributes(Literal(path)); return false; }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    private sealed class Run(string root, bool ownRights, Func<FileSystemInfo, SecurityIdentifier?> ownerOf)
    {
        public FolderContents Contents { get; } = new(root, checkNames: ownRights, checkOwners: ownRights, ownerOf);

        public List<string> Failures { get; } = [];

        /// <summary>One folder that cannot be created (a file has its name) is reported and must not keep the others from being protected.</summary>
        public void Create(string folder)
        {
            try { Directory.CreateDirectory(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Failures.Add($"{folder}: {ex.Message}"); }
        }

        /// <summary>
        /// Protects a folder of Klarix's. <paramref name="whole"/>: the folder with everything in it, else only what in it is Klarix's.
        /// <paramref name="insideProtected"/>: the parent hands its protection down, so only deviations are repaired.
        /// </summary>
        public void Protect(string folder, bool whole, bool insideProtected)
        {
            if (whole)
            {
                // The web view's own label first: it stops the stricter one of the parent from being handed down into the profile
                if (SameFolder(folder, root) && Directory.Exists(Path.Combine(root, WebViewFolder))) ProtectWebView(Path.Combine(root, WebViewFolder), insideProtected: true);
                ProtectEntry(folder, directory: true, insideProtected);
            }
            List<FileSystemInfo> entries;
            try { entries = [.. new DirectoryInfo(folder).EnumerateFileSystemInfos()]; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Failures.Add($"{folder}: {ex.Message}");
                return;
            }
            foreach (var entry in entries)
            {
                if (IsLink(entry) || !Contents.IsOwn(entry)) continue;
                if (IsWebView(entry.FullName))
                {
                    if (!whole && Contents.FirstForeign(entry.FullName) is null) ProtectWebView(entry.FullName, insideProtected: false);
                }
                else if (entry is DirectoryInfo) Protect(entry.FullName, whole || Contents.FirstForeign(entry.FullName) is null, insideProtected: whole);
                else ProtectEntry(entry.FullName, directory: false, insideProtected: whole);
            }
        }

        // The browser's renderer and utility processes run below medium integrity and load files of the profile (components the runtime downloads). The
        // profile therefore keeps Windows' default label. It holds no bookings (API answers are never cached), but the sign-in token, which the API refuses without the per-run cookie, and the names of the user.
        private void ProtectWebView(string folder, bool insideProtected) => Guarded(folder, () =>
        {
            if (ownRights && !insideProtected) EnsureRights(folder, directory: true, insideProtected);
            if (!IntegrityLabel.IsSet(folder, directory: true, IntegrityLabel.Policy.NoWrite)) IntegrityLabel.Set(folder, directory: true, IntegrityLabel.Policy.NoWrite);
        });

        private void ProtectEntry(string path, bool directory, bool insideProtected) => Guarded(path, () =>
        {
            // Rights first: changing the label needs full control, which a folder outside the profile does not always give its owner
            if (ownRights) EnsureRights(path, directory, insideProtected);
            var labelled = insideProtected ? IntegrityLabel.KeepsLowIntegrityOut(path) : IntegrityLabel.IsSet(path, directory);
            if (!labelled) IntegrityLabel.Set(path, directory);
        });

        private void EnsureRights(string path, bool directory, bool insideProtected)
        {
            FileSystemInfo entry = directory ? new DirectoryInfo(path) : new FileInfo(path);
            FileSystemSecurity Read() => entry is DirectoryInfo d ? d.GetAccessControl(AccessControlSections.Access) : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);

            // The owner first: rights that look private are worth nothing when somebody else may change them
            if (!IsOwnedByUs(entry)) throw new UnauthorizedAccessException("gehört einem anderen Windows-Konto");
            if (IsPrivate(Read(), insideProtected)) return;

            FileSystemSecurity own = directory ? new DirectorySecurity() : new FileSecurity();
            own.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var inherit = directory ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None;
            foreach (var account in new[] { Me, LocalSystem, Administrators })
            {
                own.AddAccessRule(new FileSystemAccessRule(account, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            }
            if (entry is DirectoryInfo folder) folder.SetAccessControl((DirectorySecurity)own);
            else ((FileInfo)entry).SetAccessControl((FileSecurity)own);
            if (!IsPrivate(Read(), insideProtected)) throw new IOException("die Rechte wurden vom Datenträger nicht übernommen");
        }

        /// <summary>Nobody but this user, SYSTEM and the administrators is allowed anything; on top of a protected tree nothing may come from the parent either.</summary>
        private bool IsPrivate(FileSystemSecurity security, bool insideProtected)
        {
            var allowed = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .Where(rule => rule.AccessControlType == AccessControlType.Allow).ToList();
            return (insideProtected || security.AreAccessRulesProtected)
                && allowed.All(rule => IsUs(rule.IdentityReference))
                && allowed.Any(rule => rule.IdentityReference.Equals(Me) && rule.FileSystemRights.HasFlag(FileSystemRights.FullControl));
        }

        private bool IsOwnedByUs(FileSystemInfo entry) => ownerOf(entry) is { } owner && IsUs(owner);

        private void Guarded(string path, Action protect)
        {
            try { protect(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A temporary file that is gone again is no failure
                if (Path.Exists(path)) Failures.Add($"{path}: {ex.Message}");
            }
        }

        private bool IsWebView(string path) => SameFolder(path, Path.Combine(root, WebViewFolder));
    }
}
