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
/// The whole folder is only touched when everything in it is Klarix's (or it is empty). Otherwise the folder and every foreign file stay exactly
/// as they are and only Klarix's own files are protected one by one. Nothing here ever stops the program: what does not work is one warning in the log.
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

    private const string WebViewFolder = "webview";

    // Everything Klarix writes into its data folder, as a path relative to it. The files of the server: DatabaseLocation, BackupKinds,
    // SetupCodeService and the data protection keys. One name that does not match makes the folder a shared one, so new files have to be added here.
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

    /// <summary>
    /// Protects the data folder before the server opens the database. <paramref name="announce"/> is false for the repetition right after the
    /// server's start, which only has to catch the files the database engine created meanwhile in a shared folder.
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
            var root = Path.TrimEndingDirectorySeparator(new DirectoryInfo(paths.DataDirectory).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? paths.DataDirectory);
            var drive = Path.GetPathRoot(root)!;
            if (!KeepsRights(drive))
            {
                warn($"Der Datenordner {root} liegt auf einem Netzlaufwerk oder einem Datenträger ohne Windows-Dateirechte (FAT, exFAT). Klarix kann ihn dort nicht vor anderen Konten und Programmen schützen; empfohlen ist ein Ordner auf einem lokalen NTFS-Laufwerk.");
                return Scope.Nothing;
            }

            // A standard folder that was moved away through a link has left the profile, and with it the profile's rights
            var inProfile = SameFolder(root, standardDirectory) && new DirectoryInfo(Path.GetDirectoryName(root)!).LinkTarget is null;
            var run = new Run(root, ownRights: !inProfile, ownerOf ?? Owner);
            // Created now, so in a shared folder they are protected before anything is written into them
            foreach (var folder in new[] { paths.KeysDirectory, paths.BackupDirectory, paths.LogDirectory, paths.WebViewDirectory }) run.Create(folder);
            var foreign = SameFolder(root, drive) ? drive : run.FirstForeign(root);
            if (foreign is not null && new DirectoryInfo(paths.BackupDirectory).LinkTarget is null)
            {
                // Next to foreign files the backup folder hands nothing down either: each of its subfolders is protected for itself
                foreach (var kind in BackupKinds.All) run.Create(kind.Folder(paths.BackupDirectory));
            }
            run.Protect(root, whole: foreign is null, insideProtected: false);
            if (foreign is not null)
            {
                warn($"Im Datenordner {root} liegt nicht nur Klarix (z. B. {foreign}). Die Rechte des Ordners bleiben deshalb unverändert, geschützt sind nur die Dateien von Klarix; empfohlen ist ein eigener, leerer Ordner.");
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
        if (driveRoot.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        var drive = new DriveInfo(driveRoot);
        return drive.DriveType != DriveType.Network && drive.DriveFormat is "NTFS" or "ReFS";
    }

    private static bool SameFolder(string one, string other) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)), StringComparison.OrdinalIgnoreCase);

    private static SecurityIdentifier? Owner(FileSystemInfo entry) =>
        (entry is DirectoryInfo folder ? (FileSystemSecurity)folder.GetAccessControl(AccessControlSections.Owner) : ((FileInfo)entry).GetAccessControl(AccessControlSections.Owner))
        .GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;

    private sealed class Run(string root, bool ownRights, Func<FileSystemInfo, SecurityIdentifier?> ownerOf)
    {
        private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
        private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
        private readonly SecurityIdentifier _me = WindowsIdentity.GetCurrent().User!;

        public List<string> Failures { get; } = [];

        /// <summary>One folder that cannot be created (a file has its name) is reported and must not keep the others from being protected.</summary>
        public void Create(string folder)
        {
            try { Directory.CreateDirectory(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Failures.Add($"{folder}: {ex.Message}"); }
        }

        /// <summary>
        /// The first entry below <paramref name="folder"/> that is not Klarix's, null when there is none. Links count as foreign: what is behind them
        /// is not looked at. The standard folder is Klarix's by definition and gets no rights of its own, so there only a link counts.
        /// </summary>
        public string? FirstForeign(string folder)
        {
            try
            {
                // Somebody else's folder, e.g. a second Windows account that shares it: its owner must not be shut out
                if (ownRights && !IsOwnedByUs(new DirectoryInfo(folder))) return folder;
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    // A file another account put here under one of our names stays that account's: its owner can always give itself access again
                    if (IsLink(entry) || (ownRights && (!IsOwn(entry) || !IsOwnedByUs(entry)))) return entry.FullName;
                    if (entry is DirectoryInfo && !IsWebViewProfile(entry.FullName) && FirstForeign(entry.FullName) is { } deeper) return deeper;
                }
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return folder;
            }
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
                if (IsLink(entry) || !IsOwn(entry)) continue;
                if (IsWebView(entry.FullName))
                {
                    if (!whole && FirstForeign(entry.FullName) is null) ProtectWebView(entry.FullName, insideProtected: false);
                }
                else if (entry is DirectoryInfo) Protect(entry.FullName, whole || FirstForeign(entry.FullName) is null, insideProtected: whole);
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
            foreach (var account in new[] { _me, System, Administrators })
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
                && allowed.Any(rule => rule.IdentityReference.Equals(_me) && rule.FileSystemRights.HasFlag(FileSystemRights.FullControl));
        }

        private bool IsOwnedByUs(FileSystemInfo entry) => ownerOf(entry) is { } owner && IsUs(owner);

        private bool IsUs(IdentityReference account) => account.Equals(_me) || account.Equals(System) || account.Equals(Administrators);

        private void Guarded(string path, Action protect)
        {
            try { protect(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A temporary file that is gone again is no failure
                if (Path.Exists(path)) Failures.Add($"{path}: {ex.Message}");
            }
        }

        private bool IsOwn(FileSystemInfo entry) => (entry is DirectoryInfo ? OwnFolder() : OwnFile()).IsMatch(Path.GetRelativePath(root, entry.FullName).Replace('\\', '/'));

        private bool IsWebView(string path) => SameFolder(path, Path.Combine(root, WebViewFolder));

        // The runtime's own tree: thousands of files with names Klarix does not know
        private bool IsWebViewProfile(string path) => SameFolder(path, Path.Combine(root, WebViewFolder, "EBWebView"));

        private static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }
}
