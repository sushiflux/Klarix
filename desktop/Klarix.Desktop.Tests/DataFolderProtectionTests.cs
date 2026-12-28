using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

/// <summary>The protection of the data folder against real files: labels and rights are set and read back, and a low-integrity token really tries to read.</summary>
public sealed class DataFolderProtectionTests : IDisposable
{
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);
    private readonly TempFolder _temp = new();
    private readonly List<string> _warnings = [];

    public void Dispose() => _temp.Dispose();

    private DataFolderProtection.Scope ApplyAsStandard(string folder) => DataFolderProtection.Apply(new DesktopPaths(folder), folder, _warnings.Add);

    private DataFolderProtection.Scope ApplyAsChosen(string folder) => DataFolderProtection.Apply(new DesktopPaths(folder), _temp.File("standard"), _warnings.Add);

    /// <summary>As if <paramref name="path"/> belonged to another Windows account (only an administrator could really arrange that).</summary>
    private DataFolderProtection.Scope ApplyWithForeignOwner(string folder, string path) => DataFolderProtection.Apply(new DesktopPaths(folder), _temp.File("standard"), _warnings.Add,
        entry => string.Equals(entry.FullName, path, StringComparison.OrdinalIgnoreCase) ? new SecurityIdentifier("S-1-5-21-1-2-3-1001") : WindowsIdentity.GetCurrent().User);

    internal static string Write(params string[] parts)
    {
        var file = Path.Combine(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "content");
        return file;
    }

    internal static void AllowEveryone(string path)
    {
        if (Directory.Exists(path))
        {
            var security = new DirectoryInfo(path).GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(Everyone, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(path).SetAccessControl(security);
            return;
        }
        var file = new FileInfo(path).GetAccessControl();
        file.AddAccessRule(new FileSystemAccessRule(Everyone, FileSystemRights.Read, AccessControlType.Allow));
        new FileInfo(path).SetAccessControl(file);
    }

    private static FileSystemSecurity Security(string path) =>
        Directory.Exists(path) ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();

    /// <summary>Rights, owner and label in one text, to prove that something was not touched at all.</summary>
    internal static string Everything(string path) => Security(path).GetSecurityDescriptorSddlForm(AccessControlSections.Access | AccessControlSections.Owner) + IntegrityLabel.Read(path);

    internal static void AssertPrivate(string path)
    {
        SecurityIdentifier[] ours = [WindowsIdentity.GetCurrent().User!, new(WellKnownSidType.LocalSystemSid, null), new(WellKnownSidType.BuiltinAdministratorsSid, null)];
        var accounts = Security(path).GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(rule => rule.IdentityReference).Distinct().ToList();
        Assert.Contains(ours[0], accounts);
        Assert.All(accounts, account => Assert.Contains(account, ours));
    }

    internal static void Junction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    [Fact]
    public void An_existing_installation_is_closed_to_low_integrity_processes_and_later_files_too()
    {
        var root = _temp.File("Klarix");
        string[] files =
        [
            Write(root, "klarix.db"), Write(root, "klarix.db-wal"), Write(root, "klarix.db-shm"), Write(root, "backups", "auto", "recent", "klarix-20261205-100512.db"),
            Write(root, "keys", "key-1.xml"), Write(root, "keys", SecretsStore.FileName), Write(root, "logs", "klarix-2026-12-05.log"),
        ];
        Assert.All(files, file => Assert.True(LowIntegrity.CanRead(file), $"the starting point is an unprotected {file}"));
        var rights = Security(root).GetSecurityDescriptorSddlForm(AccessControlSections.Access);

        Assert.Equal(DataFolderProtection.Scope.WholeFolder, ApplyAsStandard(root));

        Assert.All(files, file => Assert.False(LowIntegrity.CanRead(file), file));
        Assert.False(LowIntegrity.CanList(root));
        Assert.False(LowIntegrity.CanRead(Write(root, "backups", "manual", "klarix-20261206-100512.db")));
        Assert.All(files, file => Assert.Equal("content", File.ReadAllText(file)));
        // The standard folder keeps the rights of the user's profile
        Assert.Equal(rights, Security(root).GetSecurityDescriptorSddlForm(AccessControlSections.Access));
        Assert.Empty(_warnings);
    }

    [Fact]
    public void A_file_that_was_moved_in_without_a_label_is_repaired_at_the_next_start()
    {
        var root = _temp.File("Klarix");
        ApplyAsStandard(root);
        var database = Path.Combine(root, "klarix.db");
        File.Move(Write(_temp.File("elsewhere"), "klarix.db"), database);
        Assert.True(LowIntegrity.CanRead(database));
        ApplyAsStandard(root);
        Assert.False(LowIntegrity.CanRead(database));
    }

    [Fact]
    public void The_web_view_profile_keeps_the_default_label_for_the_browsers_sandboxed_processes()
    {
        var root = _temp.File("Klarix");
        var old = Write(root, "webview", "EBWebView", "Default", "Preferences");
        ApplyAsStandard(root);
        Assert.True(LowIntegrity.CanRead(old));
        Assert.True(LowIntegrity.CanRead(Write(root, "webview", "EBWebView", "component.dll")));
        // Still not writable, which is Windows' default
        Assert.Throws<UnauthorizedAccessException>(() => LowIntegrity.Run(() => { File.WriteAllText(old, "x"); return 0; }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_private_file_carries_the_label_whatever_folder_it_is_written_to(bool replacesOldFile)
    {
        var file = _temp.File("secret.dat");
        if (replacesOldFile) File.WriteAllText(file, "old");
        PrivateFile.WriteAtomic(file, "secret", ownerOnly: true);
        Assert.True(IntegrityLabel.KeepsLowIntegrityOut(file));
        Assert.False(LowIntegrity.CanRead(file));
        Assert.Equal("secret", File.ReadAllText(file));
    }

    [Theory]
    [InlineData("new")]
    [InlineData("empty")]
    [InlineData("klarix")]
    public void A_chosen_folder_that_is_new_empty_or_klarixs_gets_its_own_rights(string state)
    {
        AllowEveryone(_temp.Path);
        var root = _temp.File("data");
        if (state != "new") Directory.CreateDirectory(root);
        if (state == "klarix")
        {
            foreach (var name in new[] { "klarix.db", "klarix.lock", "program.json", "port.json", "window.json", "instance-1.json", @"logs\klarix-2026-12-05.log", @"keys\key-1.xml", @"keys\klarix-secrets.dat", @"backups\auto\.last-content", @"backups\before-migration\klarix-a-20261205-100512.db.sha256", @"webview\EBWebView\Default\Cookies" }) Write(root, name);
            // Rights of its own, not only inherited ones
            AllowEveryone(Path.Combine(root, "klarix.db"));
        }

        Assert.Equal(DataFolderProtection.Scope.WholeFolder, ApplyAsChosen(root));

        Assert.True(Security(root).AreAccessRulesProtected);
        AssertPrivate(root);
        AssertPrivate(Write(root, "klarix.db-wal"));
        foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)) AssertPrivate(entry);
        Assert.False(LowIntegrity.CanRead(Path.Combine(root, "klarix.db-wal")));
        new DesktopPaths(root).EnsureWritable();
        // Nothing to do and nothing to say the second time
        var before = Everything(root);
        Assert.Equal(DataFolderProtection.Scope.WholeFolder, ApplyAsChosen(root));
        Assert.Equal(before, Everything(root));
        Assert.Empty(_warnings);
    }

    [Fact]
    public void In_a_folder_with_foreign_content_only_klarixs_own_files_are_touched()
    {
        AllowEveryone(_temp.Path);
        var root = _temp.File("shared");
        string[] foreign = [Write(root, "holiday.jpg"), Write(root, "backups", "photos.zip"), Write(root, "logs", "other-program.log"), Path.Combine(root, "backups"), Path.Combine(root, "logs"), root];
        var before = foreign.Select(Everything).ToList();
        var database = Write(root, "klarix.db");
        var backup = Write(root, "backups", "klarix-20261205.db");

        Assert.Equal(DataFolderProtection.Scope.OwnFilesOnly, ApplyAsChosen(root));

        Assert.Equal(before, foreign.Select(Everything));
        foreach (var own in new[] { database, backup, Path.Combine(root, "keys") })
        {
            Assert.True(Security(own).AreAccessRulesProtected, own);
            AssertPrivate(own);
            Assert.True(IntegrityLabel.KeepsLowIntegrityOut(own), own);
        }
        Assert.Contains(root, Assert.Single(_warnings));

        // What the database engine creates next to the database is caught by the repetition after the server's start
        var wal = Write(root, "klarix.db-wal");
        ApplyAsChosen(root);
        AssertPrivate(wal);
        Assert.False(LowIntegrity.CanRead(wal));
        Assert.Equal(before, foreign.Select(Everything));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_users_own_files_that_are_only_named_like_klarix_keep_their_rights(bool alone)
    {
        AllowEveryone(_temp.Path);
        var root = _temp.File("shared");
        if (!alone) Write(root, "holiday.jpg");
        var photos = Directory.CreateDirectory(Path.Combine(root, "klarix-photos")).FullName;
        string[] foreign = [Write(root, "Klarix-Invoice.pdf"), Write(root, "backups", "klarix notes.txt"), photos, root];
        var before = foreign.Select(Everything).ToList();
        Assert.Equal(DataFolderProtection.Scope.OwnFilesOnly, ApplyAsChosen(root));
        Assert.Equal(before, foreign.Select(Everything));
    }

    [Fact]
    public void A_backup_made_later_next_to_foreign_files_is_protected_from_its_first_byte()
    {
        AllowEveryone(_temp.Path);
        var root = _temp.File("shared");
        Write(root, "backups", "photos.zip");
        ApplyAsChosen(root);
        foreach (var kind in BackupKinds.All)
        {
            var backup = Write(kind.Folder(Path.Combine(root, "backups")), "klarix-20261205-100512.db");
            AssertPrivate(backup);
            Assert.False(LowIntegrity.CanRead(backup), backup);
        }
    }

    [Theory]
    [InlineData("klarix.db")]
    [InlineData(@"keys\klarix-secrets.dat")]
    [InlineData(@"webview\EBWebView")]
    public void A_file_another_account_planted_under_our_name_is_not_taken_for_ours(string name)
    {
        var root = _temp.File("data");
        Write(root, "klarix.lock");
        var planted = Path.Combine(root, name);
        if (name.EndsWith("EBWebView", StringComparison.Ordinal)) Directory.CreateDirectory(planted);
        else Write(planted);
        Assert.Equal(DataFolderProtection.Scope.OwnFilesOnly, ApplyWithForeignOwner(root, planted));
        Assert.Contains(_warnings, warning => warning.Contains(planted));
        AssertPrivate(Path.Combine(root, "klarix.lock"));
    }

    [Fact]
    public void One_folder_that_cannot_be_created_does_not_leave_the_database_unprotected()
    {
        var root = _temp.File("Klarix");
        var database = Write(root, "klarix.db");
        Write(root, "logs");
        Assert.Equal(DataFolderProtection.Scope.WholeFolder, ApplyAsStandard(root));
        Assert.False(LowIntegrity.CanRead(database));
        Assert.Contains("logs", Assert.Single(_warnings));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_standard_folder_moved_out_of_the_profile_through_a_link_gets_its_own_rights(bool parent)
    {
        AllowEveryone(_temp.Path);
        var link = _temp.File("Company");
        var standard = Path.Combine(link, "Klarix");
        var elsewhere = Directory.CreateDirectory(_temp.File("moved")).FullName;
        var real = parent ? Path.Combine(elsewhere, "Klarix") : elsewhere;
        var database = Write(real, "klarix.db");
        if (!parent) Directory.CreateDirectory(link);
        Junction(parent ? link : standard, elsewhere);

        Assert.Equal(DataFolderProtection.Scope.WholeFolder, ApplyAsStandard(standard));

        AssertPrivate(database);
        Assert.False(LowIntegrity.CanRead(database));
        Directory.Delete(parent ? link : standard);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_lies_behind_a_link_is_never_touched(bool standard)
    {
        var root = _temp.File("Klarix");
        var database = Write(root, "klarix.db");
        var elsewhere = Path.GetDirectoryName(Write(_temp.File("elsewhere"), "klarix-photo.jpg"))!;
        Junction(Path.Combine(root, "backups"), elsewhere);
        string[] outside = [elsewhere, Path.Combine(elsewhere, "klarix-photo.jpg")];
        var before = outside.Select(Everything).ToList();

        Assert.Equal(DataFolderProtection.Scope.OwnFilesOnly, standard ? ApplyAsStandard(root) : ApplyAsChosen(root));

        Assert.Equal(before, outside.Select(Everything));
        Assert.False(LowIntegrity.CanRead(database));
        Directory.Delete(Path.Combine(root, "backups"));
    }

    [Fact]
    public void A_place_without_windows_rights_is_left_alone_and_nothing_ever_stops_the_start()
    {
        Assert.False(DataFolderProtection.KeepsRights(@"\\server\share\"));
        Assert.True(DataFolderProtection.KeepsRights(Path.GetPathRoot(Environment.SystemDirectory)!));
        // A file where the folder should be: the check after it reports the error, the protection only warns
        Assert.Equal(DataFolderProtection.Scope.Nothing, ApplyAsChosen(Write(_temp.Path, "blocked")));
        Assert.Single(_warnings);
    }
}
