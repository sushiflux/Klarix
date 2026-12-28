using System.Security.AccessControl;
using System.Security.Principal;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Desktop.Hosting;
using static Klarix.Desktop.Tests.DataFolderProtectionTests;
using ForeignKind = Klarix.Desktop.Hosting.DataFolderProtection.ForeignKind;

namespace Klarix.Desktop.Tests;

/// <summary>A data folder chosen by hand must be Klarix's alone: what is refused and why, that nothing is touched then, and that nothing of Klarix's own is ever taken for foreign.</summary>
[Collection("Process state")]
public sealed class DataFolderCheckTests : IDisposable
{
    private static readonly SecurityIdentifier Stranger = new("S-1-5-21-1-2-3-1001");
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private DataFolderRefusal? Check(string folder, Func<FileSystemInfo, SecurityIdentifier?>? ownerOf = null, Func<string, bool>? keepsRights = null) =>
        DataFolderCheck.Check(folder, [_temp.File("standard"), _temp.File("development")], ownerOf, keepsRights);

    private static SecurityIdentifier? OwnedByStranger(FileSystemInfo entry, string path) =>
        string.Equals(entry.FullName, path, StringComparison.OrdinalIgnoreCase) ? Stranger : WindowsIdentity.GetCurrent().User;

    /// <summary>Every entry with its rights, owner, label, times and content, the folder itself included.</summary>
    private static List<string> Snapshot(string root) =>
        [.. Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Prepend(root).Order(StringComparer.Ordinal)
            .Select(path => $"{path} {Everything(path)} {File.GetAttributes(path)} {File.GetCreationTimeUtc(path):O} {File.GetLastWriteTimeUtc(path):O} {(File.Exists(path) ? File.ReadAllText(path) : null)}")];

    /// <summary>What a used data folder holds, a crash at any moment included. The names come from the code that writes them where it offers them.</summary>
    private static IEnumerable<string> EverythingKlarixWrites()
    {
        var location = new DatabaseLocation(@"C:\data");
        var paths = new DesktopPaths(@"C:\data");
        var database = new[] { location.FilePath, location.ImportTempPath, location.ImportReadyPath, location.FilePath + RestoreCommand.TempSuffix, location.FilePath + ".replaced-20261228-101112", @"C:\data\klarix-probe-20261228-101112.db", @"C:\data\klarix-probe-20261228-101112.db.tmp" };
        var written = new[] { paths.PortFile, paths.ProgramSettingsFile, paths.WindowStateFile, paths.InstanceFile, paths.AutostartTestFile, location.MarkerPath };
        List<string> files =
        [
            .. database.SelectMany(file => new[] { file, file + "-wal", file + "-shm", file + "-journal" }),
            .. written, .. written.Select(file => file + ".tmp"),
            location.LockPath, @"C:\data\setup-code.txt", @"C:\data\.write-test-4711.tmp",
            paths.SecretsFile, paths.SecretsFile + ".tmp", paths.SecretsFile + ".0123456789abcdef.tmp",
            Path.Combine(paths.KeysDirectory, $"key-{Guid.NewGuid()}.xml"), Path.Combine(paths.KeysDirectory, $"revocation-{Guid.NewGuid()}.xml"), Path.Combine(paths.KeysDirectory, $"{Guid.NewGuid()}.tmp"),
            Path.Combine(paths.LogDirectory, DailyLogFile.FileNameFor(new DateTime(2026, 12, 28))),
            Path.Combine(paths.WebViewDirectory, "EBWebView", "Default", "Cache", "f_00001"), Path.Combine(paths.WebViewDirectory, "EBWebView", "Local State"),
            Path.Combine(paths.BackupDirectory, "auto", ".last-content"), Path.Combine(paths.BackupDirectory, "auto", ".last-content.tmp"),
        ];
        foreach (var kind in BackupKinds.All)
        {
            foreach (var name in new[] { "klarix-20261228-101112.db", "klarix-20261228.db", "klarix-before-20261203000000_InitialCreate-20261228-101112.db", "klarix-before-restore-20261228-101112.db" })
            {
                var backup = Path.Combine(kind.Folder(paths.BackupDirectory), name);
                files.AddRange([backup, backup + ".sha256", backup + ".sha256.tmp", backup + ".tmp", backup + ".tmp-journal", backup + ".tmp-wal", backup + ".unchecked", backup + ".unchecked-wal"]);
            }
        }
        return files.Select(file => Path.GetRelativePath(@"C:\data", file));
    }

    [Fact]
    public void A_folder_that_is_missing_empty_or_full_of_klarixs_own_files_is_accepted_and_only_read()
    {
        var root = _temp.File("data");
        Assert.Null(Check(root));
        Assert.False(Directory.Exists(root));
        Directory.CreateDirectory(root);
        Assert.Null(Check(root));
        foreach (var name in EverythingKlarixWrites()) Write(root, name);
        var before = Snapshot(root);
        Assert.Null(Check(root)?.Found);
        Assert.Equal(before, Snapshot(root));
    }

    [Fact]
    public void The_second_start_in_a_folder_the_program_protected_and_used_is_accepted()
    {
        var root = _temp.File("data");
        var paths = new DesktopPaths(root);
        Assert.Null(Check(root));
        Assert.Equal(DataFolderProtection.Scope.WholeFolder, DataFolderProtection.Apply(paths, _temp.File("standard"), Assert.Fail));
        paths.EnsureWritable();
        new ProgramSettings("dark", "de", "nightly").Save(paths.ProgramSettingsFile);
        DesktopPort.Remember(root, 50123, null);
        SecretsStore.LoadOrCreate(paths.SecretsFile, new DpapiProtector());
        new DailyLogFile(paths.LogDirectory).Write("line");
        Assert.Null(Check(root)?.Found);
    }

    [Theory]
    [InlineData("holiday.jpg", "holiday.jpg")]
    [InlineData("Klarix-Invoice.pdf", "Klarix-Invoice.pdf")]
    [InlineData(@"backups\photos.zip", @"backups\photos.zip")]
    [InlineData(@"keys\notes.txt", @"keys\notes.txt")]
    [InlineData(@"other program\settings.ini", "other program")]
    [InlineData(@"webview\holiday.jpg", @"webview\holiday.jpg")]
    [InlineData(@"desktop.ini\file.txt", "desktop.ini")]
    public void A_foreign_name_is_refused_and_the_folder_stays_exactly_as_it_is(string file, string named)
    {
        AllowEveryone(_temp.Path);
        var root = _temp.File("data");
        Write(root, "klarix.db");
        Write(root, file);
        var before = Snapshot(root);

        var refusal = Check(root);

        Assert.Equal(new DataFolderProtection.Foreign(Path.Combine(root, named), ForeignKind.Name), refusal?.Found);
        Assert.Equal((root, false), (refusal!.Folder, refusal.AboutFolder));
        Assert.Equal(before, Snapshot(root));
    }

    [Fact]
    public void A_link_is_refused_and_what_is_behind_it_is_not_looked_at()
    {
        var root = _temp.File("data");
        Directory.CreateDirectory(root);
        var elsewhere = Path.GetDirectoryName(Write(_temp.File("elsewhere"), "klarix.db"))!;
        var link = Path.Combine(root, "backups");
        Junction(link, elsewhere);
        var before = Snapshot(elsewhere);
        Assert.Equal(new DataFolderProtection.Foreign(link, ForeignKind.Link), Check(root)?.Found);
        Assert.Equal(before, Snapshot(elsewhere));
        Assert.Equal([link], Directory.EnumerateFileSystemEntries(root));
        Directory.Delete(link);
    }

    [Fact]
    public void A_chosen_folder_that_is_itself_a_link_is_judged_by_the_folder_it_leads_to()
    {
        var real = Directory.CreateDirectory(_temp.File("real")).FullName;
        var link = _temp.File("link");
        Junction(link, real);
        Assert.Null(Check(link));
        var foreign = Write(real, "holiday.jpg");
        Assert.Equal(new DataFolderProtection.Foreign(foreign, ForeignKind.Name), Check(link)?.Found);
        var owned = Check(link, entry => OwnedByStranger(entry, real));
        Assert.Equal((ForeignKind.Owner, true), (owned!.Found.Kind, owned.AboutFolder));
        Directory.Delete(link);
    }

    [Theory]
    [InlineData("")]
    [InlineData("klarix.db")]
    [InlineData(@"keys\klarix-secrets.dat")]
    [InlineData(@"webview\EBWebView")]
    [InlineData("desktop.ini")]
    public void What_belongs_to_another_account_is_refused_for_that_reason(string name)
    {
        var root = _temp.File("data");
        Write(root, "klarix.lock");
        var planted = name.Length == 0 ? root : Path.Combine(root, name);
        if (name.EndsWith("EBWebView", StringComparison.Ordinal)) Directory.CreateDirectory(planted);
        else if (name.Length > 0) Write(planted);
        var refusal = Check(root, entry => OwnedByStranger(entry, planted));
        Assert.Equal(new DataFolderProtection.Foreign(planted, ForeignKind.Owner, Stranger.Value), refusal?.Found);
        Assert.Equal(name.Length == 0, refusal!.AboutFolder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("backups")]
    public void A_folder_that_cannot_be_listed_is_refused_with_windows_own_reason(string name)
    {
        var root = _temp.File("data");
        var locked = Directory.CreateDirectory(Path.Combine(root, name)).FullName.TrimEnd('\\');
        var info = new DirectoryInfo(locked);
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = info.GetAccessControl();
        security.AddAccessRule(rule);
        info.SetAccessControl(security);
        try
        {
            var before = Everything(locked);
            var refusal = Check(root);
            Assert.Equal((locked, ForeignKind.Unreadable), (refusal?.Found.Path, refusal?.Found.Kind));
            Assert.False(string.IsNullOrWhiteSpace(refusal!.Found.Cause));
            Assert.Equal(before, Everything(locked));
        }
        finally
        {
            security.RemoveAccessRule(rule);
            info.SetAccessControl(security);
        }
    }

    [Fact]
    public void An_owner_nobody_can_name_is_not_called_another_account()
    {
        var root = Directory.CreateDirectory(_temp.File("data")).FullName;
        Assert.Equal(new DataFolderProtection.Foreign(root, ForeignKind.Unreadable), Check(root, _ => null)?.Found);
    }

    [Fact]
    public void The_root_of_a_drive_is_refused()
    {
        var drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        var refusal = Check(drive);
        Assert.Equal(new DataFolderProtection.Foreign(drive, ForeignKind.DriveRoot), refusal?.Found);
        Assert.True(refusal!.AboutFolder);
        // A stick or a share may be Klarix's alone: there its root is looked at like any other folder
        Assert.Equal(ForeignKind.Name, Check(drive, keepsRights: _ => false)?.Found.Kind);
    }

    [Fact]
    public void On_a_drive_without_windows_rights_only_the_names_count()
    {
        var root = _temp.File("data");
        Write(root, "klarix.db");
        Assert.Null(Check(root, _ => Stranger, _ => false));
        var foreign = Write(root, "holiday.jpg");
        Assert.Equal(new DataFolderProtection.Foreign(foreign, ForeignKind.Name), Check(root, _ => Stranger, _ => false)?.Found);
    }

    [Fact]
    public void Files_windows_explorer_creates_by_itself_are_tolerated_and_the_folder_is_still_protected_as_a_whole()
    {
        AllowEveryone(_temp.Path);
        var root = _temp.File("data");
        foreach (var name in new[] { "desktop.ini", "Thumbs.db", @"backups\Desktop.ini", @"logs\thumbs.db" }) Write(root, name);
        Assert.Null(Check(root)?.Found);
        Assert.Equal(DataFolderProtection.Scope.WholeFolder, DataFolderProtection.Apply(new DesktopPaths(root), _temp.File("standard"), Assert.Fail));
        foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Prepend(root)) AssertPrivate(entry);
    }

    [Fact]
    public void An_entry_that_disappears_during_the_look_is_no_reason()
    {
        var root = _temp.File("data");
        var temporary = Write(root, "port.json.tmp");
        Assert.Null(Check(root, entry =>
        {
            if (entry.FullName != temporary) return WindowsIdentity.GetCurrent().User;
            File.Delete(temporary);
            throw new FileNotFoundException();
        }));
    }

    [Fact]
    public void A_foreign_file_that_is_gone_a_moment_later_is_no_reason()
    {
        var root = _temp.File("data");
        var scan = Write(root, "scanner.part");
        var looks = 0;
        Assert.Null(Check(root, keepsRights: _ =>
        {
            if (++looks == 2) File.Delete(scan);
            return true;
        }));
        Assert.Equal(2, looks);
    }

    [Theory]
    [InlineData("standard")]
    [InlineData("development")]
    public void The_standard_and_the_development_folder_are_never_refused(string name)
    {
        var folder = _temp.File(name);
        Write(folder, "holiday.jpg");
        Assert.Null(Check(folder));
        Assert.Null(Check(folder.ToUpperInvariant() + "\\"));
        Assert.NotNull(Check(Path.Combine(_temp.Path, name, ".."))); // its parent is not
    }

    [Fact]
    public void Only_a_folder_named_by_the_variable_is_checked()
    {
        var before = Environment.GetEnvironmentVariable(DesktopPaths.DataDirectoryVariable);
        try
        {
            Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, null);
            Assert.Null(DataFolderCheck.Run());
            // The real standard folder: recognised by its name, nothing in it is read
            Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, DesktopPaths.StandardDataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
            Assert.Null(DataFolderCheck.Run());
            Write(_temp.Path, "holiday.jpg");
            Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, _temp.Path);
            Assert.Equal(ForeignKind.Name, DataFolderCheck.Run()?.Found.Kind);
        }
        finally { Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, before); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Klarixs_files_moved_or_copied_out_of_a_shared_folder_make_a_fully_protected_one(bool move)
    {
        AllowEveryone(_temp.Path);
        var shared = _temp.File("shared");
        Write(shared, "holiday.jpg");
        foreach (var name in new[] { "klarix.db", "klarix.db-wal", "klarix-database.json", "klarix.lock", "program.json", "port.json", "window.json", @"backups\manual\klarix-20261228-101112.db", @"logs\klarix-2026-12-28.log", @"webview\EBWebView\Local State" }) Write(shared, name);
        // As a version before the refusal left it: every file protected for itself, the folder not
        Assert.Equal(DataFolderProtection.Scope.OwnFilesOnly, DataFolderProtection.Apply(new DesktopPaths(shared), _temp.File("standard"), _ => { }));
        var secrets = SecretsStore.LoadOrCreate(new DesktopPaths(shared).SecretsFile, new DpapiProtector());
        Assert.NotNull(Check(shared));

        var own = Directory.CreateDirectory(_temp.File("own")).FullName;
        foreach (var entry in new DirectoryInfo(shared).EnumerateFileSystemInfos().Where(entry => entry.Name != "holiday.jpg"))
        {
            var target = Path.Combine(own, entry.Name);
            if (entry is FileInfo file) { if (move) file.MoveTo(target); else file.CopyTo(target); }
            else if (move) ((DirectoryInfo)entry).MoveTo(target);
            else CopyFolder(entry.FullName, target);
        }

        Assert.Null(Check(own)?.Found);
        Assert.Equal(DataFolderProtection.Scope.WholeFolder, DataFolderProtection.Apply(new DesktopPaths(own), _temp.File("standard"), Assert.Fail));
        foreach (var entry in Directory.EnumerateFileSystemEntries(own, "*", SearchOption.AllDirectories).Prepend(own)) AssertPrivate(entry);
        Assert.Equal(secrets, SecretsStore.Load(new DesktopPaths(own).SecretsFile, new DpapiProtector()));
    }

    [Theory]
    [InlineData(@"\\?\")]
    [InlineData("//?/")]
    [InlineData(@"\\.\")]
    public void A_literal_spelling_of_the_path_changes_neither_the_judgement_nor_the_protection(string prefix)
    {
        AllowEveryone(_temp.Path);
        var root = _temp.File("data");
        var spelled = Path.GetFullPath(prefix + root);
        Write(root, "klarix.db");
        Assert.Equal(ForeignKind.Owner, Check(spelled, entry => OwnedByStranger(entry, root))?.Found.Kind);
        Assert.Null(Check(spelled));
        Assert.Equal(DataFolderProtection.Scope.WholeFolder, DataFolderProtection.Apply(new DesktopPaths(spelled), _temp.File("standard"), Assert.Fail));
        AssertPrivate(root);
        AssertPrivate(Path.Combine(root, "klarix.db"));
        Assert.Equal(ForeignKind.DriveRoot, Check(Path.GetFullPath(prefix + Path.GetPathRoot(Environment.SystemDirectory)))?.Found.Kind);
    }

    [Theory]
    [InlineData("holiday.jpg.")]
    [InlineData("holiday.jpg ")]
    [InlineData("klarix.db ")]
    [InlineData("desktop.ini.")]
    [InlineData(@"backups\holiday.jpg.")]
    public void A_foreign_name_that_ends_with_a_dot_or_a_space_is_not_taken_for_gone(string name)
    {
        var root = _temp.File("data");
        Write(root, "klarix.db");
        Directory.CreateDirectory(Path.Combine(root, "backups"));
        var literal = @"\\?\" + Path.Combine(root, name.TrimEnd('.', ' ')) + name[^1];
        File.WriteAllText(literal, "x");
        try { Assert.Equal((literal[4..], ForeignKind.Name), Check(root) is { } refusal ? (refusal.Found.Path, refusal.Found.Kind) : default); }
        finally { File.Delete(literal); }
    }

    [Fact]
    public void A_foreign_folder_whose_name_ends_with_a_dot_is_refused_and_a_chosen_one_is_looked_at_itself()
    {
        var root = _temp.File("data");
        Directory.CreateDirectory(root);
        var dotted = @"\\?\" + root + ".";
        Directory.CreateDirectory(dotted);
        try
        {
            File.WriteAllText(dotted + @"\holiday.jpg", "x");
            Assert.Null(Check(root));
            Assert.Equal(ForeignKind.Name, Check(dotted)?.Found.Kind);
            File.Delete(dotted + @"\holiday.jpg");
            Assert.Null(Check(dotted)?.Found);
            Assert.Equal(ForeignKind.Name, Check(_temp.Path)?.Found.Kind);
        }
        finally { Directory.Delete(dotted, recursive: true); }
    }

    [Fact]
    public void A_drive_letter_that_stands_for_a_folder_is_judged_as_that_folder()
    {
        var root = Directory.CreateDirectory(_temp.File("data")).FullName;
        var letter = "YXWVUTSR".Select(l => $"{l}:").First(l => !Directory.Exists(l + @"\"));
        Subst($"{letter} \"{root}\"");
        try
        {
            Assert.Null(Check(letter + @"\")?.Found);
            var foreign = Write(root, "holiday.jpg");
            var refusal = Check(letter + @"\");
            Assert.Equal(new DataFolderProtection.Foreign(foreign, ForeignKind.Name), refusal?.Found);
            Assert.False(refusal!.AboutFolder);
        }
        finally { Subst($"{letter} /D"); }
    }

    [Fact]
    public void A_link_further_up_leads_to_the_same_folder()
    {
        var real = _temp.File("real");
        var data = Directory.CreateDirectory(Path.Combine(real, "data")).FullName;
        var link = _temp.File("link");
        Junction(link, real);
        try
        {
            var chosen = Path.Combine(link, "data");
            Assert.Null(Check(chosen)?.Found);
            Assert.True(Check(chosen, entry => OwnedByStranger(entry, data))!.AboutFolder);
            Assert.Equal(Path.Combine(real, "new", "data"), DataFolderProtection.RealFolder(Path.Combine(link, "new", "data")));
            Assert.Equal(new DataFolderProtection.Foreign(Write(data, "holiday.jpg"), ForeignKind.Name), Check(chosen)?.Found);
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void The_standard_folder_is_recognised_in_every_spelling_and_kept_from_a_test_run()
    {
        var profile = _temp.File("profile");
        var standard = DesktopPaths.StandardDataDirectory(profile);
        Write(standard, "holiday.jpg");
        var link = _temp.File("link");
        Junction(link, standard);
        try
        {
            foreach (var spelled in new[] { @"\\?\" + standard, link })
            {
                Assert.Null(DataFolderCheck.Check(spelled, [standard]));
                Assert.True(DesktopPaths.IsInsideRealDataRoot(spelled, profile));
            }
            Assert.True(DesktopPaths.IsInsideRealDataRoot(Path.Combine(link, "new"), profile));
            Assert.False(DesktopPaths.IsInsideRealDataRoot(@"\\?\" + _temp.File("data"), profile));
        }
        finally { Directory.Delete(link); }
    }

    private static void Subst(string arguments)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("subst.exe", arguments) { CreateNoWindow = true, UseShellExecute = false })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var folder in Directory.EnumerateDirectories(from)) CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
    }
}
