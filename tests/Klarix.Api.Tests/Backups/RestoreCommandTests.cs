using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Sqlite;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Backups;

// The command "restore <file>": it replaces the database with a checked backup while Klarix is not
// running, saves what it replaces, and refuses everything unsafe before the first change.
public class RestoreCommandTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object? Value(string file) =>
        BackupKit.Sql(file, "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = 'restore.state';");

    // A data folder whose database said "old" when the returned backup was made and says "new" now.
    private static async Task<(BackupKit Kit, BackupInfo Backup)> OldBackupNewDatabaseAsync()
    {
        var kit = new BackupKit();
        kit.Change("restore.state", "old");
        var backup = await kit.Service.CreateAsync("manual", Ct);
        kit.Change("restore.state", "new");
        return (kit, backup);
    }

    private static async Task<(int Exit, string Out, string Error)> RunAsync(BackupKit kit, params string[] args)
    {
        SqliteConnections.ClearPool(kit.DbFile);
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await RestoreCommand.RunAsync(args, kit.Location, output, error, kit.Time, Ct);
        return (exit, output.ToString(), error.ToString());
    }

    private static void AssertNothingLeftBehind(BackupKit kit) =>
        Assert.Empty(Directory.GetFiles(kit.DataRoot, "*.restore.tmp*"));

    [Fact]
    public async Task A_backup_replaces_the_database_the_replaced_state_is_kept_and_the_app_starts_on_it()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;

        var result = await RunAsync(kit, backup.FileName);

        Assert.Equal(0, result.Exit);
        Assert.Equal("", result.Error);
        Assert.Equal("old", Value(kit.DbFile));
        Assert.Contains("[Klarix] Wiederhergestellt: " + backup.FileName, result.Out);
        Assert.Matches(@"\[Klarix\]   SystemSettings: \d+ Zeilen?", result.Out);
        Assert.Contains("Klarix kann jetzt wieder gestartet werden.", result.Out);

        var saved = Assert.Single(kit.Files(BackupKind.BeforeRestore));
        Assert.Equal("klarix-before-restore-20261205-100000.db", saved);
        Assert.Equal("new", Value(Path.Combine(kit.Folder(BackupKind.BeforeRestore), saved)));
        Assert.True(File.Exists(Path.Combine(kit.Folder(BackupKind.BeforeRestore), saved + ".sha256")));
        AssertNothingLeftBehind(kit);
        Assert.True(File.Exists(backup.Path), "the backup that was restored stays");

        using var harness = new DatabaseHarness(kit.DataRoot);
        Assert.True(await harness.StartAsync(), string.Join("\n", harness.Log.All));
        Assert.Equal("wal", BackupKit.Sql(kit.DbFile, "PRAGMA journal_mode;"));
        Assert.Equal("old", Value(kit.DbFile));
    }

    [Fact]
    public async Task A_leftover_wal_and_shm_next_to_the_old_file_are_removed_so_they_cannot_damage_the_restored_one()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        var wal = kit.Location.WalPath;
        var shm = kit.Location.ShmPath;
        await File.WriteAllBytesAsync(wal, Enumerable.Repeat((byte)0x5A, 8192).ToArray(), Ct);
        await File.WriteAllBytesAsync(shm, new byte[32768], Ct);

        var result = await RunAsync(kit, backup.FileName);

        Assert.Equal(0, result.Exit);
        Assert.False(File.Exists(wal));
        Assert.False(File.Exists(shm));
        Assert.Equal("old", Value(kit.DbFile));
        Assert.Equal("ok", BackupKit.Sql(kit.DbFile, "PRAGMA integrity_check;"));
    }

    [Fact]
    public async Task While_klarix_runs_nothing_is_touched()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        using var running = new SingleInstanceLock(kit.Location);
        Assert.True(running.TryAcquire());

        var result = await RunAsync(kit, backup.FileName);

        Assert.Equal(1, result.Exit);
        Assert.Equal("[Klarix] Klarix läuft noch (Sperrdatei klarix.lock belegt). Zuerst Klarix beenden, dann erneut wiederherstellen." + Environment.NewLine, result.Error);
        Assert.Equal("new", Value(kit.DbFile));
        Assert.Empty(kit.Files(BackupKind.BeforeRestore));
        AssertNothingLeftBehind(kit);
    }

    [Fact]
    public async Task A_backup_from_a_newer_version_is_refused()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        var foreign = Path.Combine(kit.DataRoot, "elsewhere", "newer.db");
        Directory.CreateDirectory(Path.GetDirectoryName(foreign)!);
        File.Copy(backup.Path, foreign);   // no .sha256 next to the copy
        BackupKit.Sql(foreign, "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('99991231235959_FromTheFuture', '99.0.0');");

        var result = await RunAsync(kit, foreign);

        Assert.Equal(1, result.Exit);
        Assert.Contains("stammt von einer neueren Klarix-Version (Migration 99991231235959_FromTheFuture ist hier unbekannt)", result.Error);
        Assert.Contains("Die Datenbank wurde nicht verändert.", result.Error);
        Assert.Equal("new", Value(kit.DbFile));
        Assert.Empty(kit.Files(BackupKind.BeforeRestore));
        AssertNothingLeftBehind(kit);
    }

    [Fact]
    public async Task A_backup_that_no_longer_matches_its_checksum_file_is_refused()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        BackupKit.Sql(backup.Path, "UPDATE \"SystemSettings\" SET \"Value\" = 'tampered' WHERE \"Key\" = 'restore.state';");

        var result = await RunAsync(kit, backup.FileName);

        Assert.Equal(1, result.Exit);
        Assert.Contains("Die Prüfsumme von", result.Error);
        Assert.Contains("stimmt nicht", result.Error);
        Assert.Equal("new", Value(kit.DbFile));
        Assert.Empty(kit.Files(BackupKind.BeforeRestore));
        AssertNothingLeftBehind(kit);
    }

    [Fact]
    public async Task A_damaged_backup_is_refused_and_the_database_stays_as_it_is()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        var damaged = Path.Combine(kit.DataRoot, "elsewhere", "damaged.db");
        Directory.CreateDirectory(Path.GetDirectoryName(damaged)!);
        File.Copy(backup.Path, damaged);
        await using (var stream = new FileStream(damaged, FileMode.Open, FileAccess.Write))
        {
            var length = stream.Length;
            stream.Seek(4096, SeekOrigin.Begin);
            await stream.WriteAsync(Enumerable.Repeat((byte)0xAB, (int)(length - 4096)).ToArray(), Ct);
        }

        var result = await RunAsync(kit, damaged);

        Assert.Equal(1, result.Exit);
        Assert.Contains("Die Sicherung ist nicht brauchbar", result.Error);
        Assert.Contains("Die Datenbank wurde nicht verändert.", result.Error);
        Assert.Equal("new", Value(kit.DbFile));
        Assert.Empty(kit.Files(BackupKind.BeforeRestore));
        AssertNothingLeftBehind(kit);
    }

    // A file to restore can come from a folder other people can write to (BACKUP_PATH on a network share). A trigger in it
    // would run inside Klarix on every matching write (here: whoever signs in becomes administrator), a view could stand in
    // for a table. Klarix's own schema has neither, so a backup with one is refused before anything is changed.
    [Theory]
    [InlineData("CREATE TRIGGER pt_backdoor AFTER INSERT ON \"RefreshTokens\" BEGIN UPDATE \"Users\" SET \"Role\" = 'Administrator' WHERE \"Id\" = NEW.\"UserId\"; END;", "pt_backdoor")]
    [InlineData("CREATE VIEW pt_view AS SELECT \"Username\", \"PasswordHash\" FROM \"Users\";", "pt_view")]
    public async Task A_backup_with_a_trigger_or_view_that_Klarix_never_creates_is_refused(string plant, string name)
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        var planted = Path.Combine(kit.DataRoot, "elsewhere", "planted.db");
        Directory.CreateDirectory(Path.GetDirectoryName(planted)!);
        File.Copy(backup.Path, planted);   // no .sha256 next to the copy
        BackupKit.Sql(planted, plant);

        var result = await RunAsync(kit, planted);

        Assert.Equal(1, result.Exit);
        Assert.Contains("enthält Datenbank-Objekte, die Klarix nie anlegt", result.Error);
        Assert.Contains(name, result.Error);
        Assert.Contains("Die Datenbank wurde nicht verändert.", result.Error);
        Assert.Equal("new", Value(kit.DbFile));
        Assert.Equal(0L, BackupKit.Sql(kit.DbFile, "SELECT COUNT(*) FROM sqlite_master WHERE type IN ('trigger', 'view');"));
        Assert.Empty(kit.Files(BackupKind.BeforeRestore));
        AssertNothingLeftBehind(kit);
    }

    [Fact]
    public async Task A_file_that_is_a_copy_of_a_running_database_with_its_own_wal_is_refused()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        var copy = Path.Combine(kit.DataRoot, "elsewhere", "copy.db");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(backup.Path, copy);
        await File.WriteAllBytesAsync(copy + "-wal", new byte[4096], Ct);

        var result = await RunAsync(kit, copy);

        Assert.Equal(1, result.Exit);
        Assert.Contains("liegt eine -wal-Datei", result.Error);
        Assert.Equal("new", Value(kit.DbFile));
    }

    [Fact]
    public async Task A_name_is_found_in_the_subfolders_and_an_absolute_path_works_too_and_an_unknown_name_is_reported()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;

        var unknown = await RunAsync(kit, "klarix-does-not-exist.db");
        Assert.Equal(1, unknown.Exit);
        Assert.Contains("klarix-does-not-exist.db wurde nicht gefunden", unknown.Error);
        Assert.Equal("new", Value(kit.DbFile));

        var byAbsolutePath = await RunAsync(kit, backup.Path);
        Assert.Equal(0, byAbsolutePath.Exit);
        Assert.Equal("old", Value(kit.DbFile));

        kit.Change("restore.state", "newer");
        kit.Time.Advance(TimeSpan.FromMinutes(1));
        var byRelativePath = await RunAsync(kit, Path.Combine("manual", backup.FileName));
        Assert.Equal(0, byRelativePath.Exit);
        Assert.Equal("old", Value(kit.DbFile));
        Assert.Equal(2, kit.Files(BackupKind.BeforeRestore).Length);
    }

    [Fact]
    public async Task A_damaged_current_database_is_replaced_and_its_files_are_kept_unchanged()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        SqliteConnections.ClearPool(kit.DbFile);
        await using (var stream = new FileStream(kit.DbFile, FileMode.Open, FileAccess.Write))
        {
            var length = stream.Length;
            stream.Seek(4096, SeekOrigin.Begin);
            await stream.WriteAsync(Enumerable.Repeat((byte)0xCD, (int)(length - 4096)).ToArray(), Ct);
        }

        var result = await RunAsync(kit, backup.FileName);

        Assert.Equal(0, result.Exit);
        Assert.Equal("old", Value(kit.DbFile));
        Assert.Contains("ließ sich nicht als Sicherung prüfen", result.Out);
        var kept = Assert.Single(Directory.GetFiles(kit.Folder(BackupKind.BeforeRestore)));
        Assert.EndsWith(".db.unchecked", kept);
    }

    [Fact]
    public async Task Without_a_current_database_a_backup_can_still_be_restored()
    {
        using var source = new BackupKit();
        source.Change("restore.state", "old");
        var backup = await source.Service.CreateAsync("manual", Ct);
        using var empty = new TempDir();
        var location = new DatabaseLocation(empty.Path);
        var output = new StringWriter();

        var exit = await RestoreCommand.RunAsync([backup.Path], location, output, new StringWriter(), TimeProvider.System, Ct);

        Assert.Equal(0, exit);
        Assert.Contains("Es gibt keine aktuelle Datenbank; nichts zu sichern.", output.ToString());
        Assert.Equal("old", Value(location.FilePath));
        using var harness = new DatabaseHarness(empty.Path);
        Assert.True(await harness.StartAsync(), string.Join("\n", harness.Log.All));
    }

    [Fact]
    public async Task Without_an_argument_the_command_says_how_it_is_called_and_lists_the_backups()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;

        var result = await RunAsync(kit);

        Assert.Equal(1, result.Exit);
        Assert.Contains("Aufruf: restore <Datei>", result.Error);
        Assert.Contains(Path.Combine("manual", backup.FileName), result.Error);
        Assert.Equal("new", Value(kit.DbFile));
    }

    [Fact]
    public async Task A_failing_move_of_the_wal_leaves_the_database_in_place_with_its_wal_and_puts_back_what_was_moved()
    {
        using var dir = new TempDir();
        var location = new DatabaseLocation(dir.Path);
        await File.WriteAllTextAsync(location.FilePath, "database", Ct);
        await File.WriteAllTextAsync(location.WalPath, "newest transactions", Ct);
        await File.WriteAllTextAsync(location.ShmPath, "index", Ct);
        var moved = Path.Combine(dir.Path, "aside", "klarix.db.unchecked");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        // Something is in the way of the -wal only, so that this one move fails (the moves of a cross-volume copy can fail like this).
        await File.WriteAllTextAsync(moved + "-wal", "in the way", Ct);

        Assert.ThrowsAny<IOException>(() => RestoreCommand.MoveStateAside(location, moved));

        // The database must not be gone from the data folder while its -wal is still there: a second restore would delete the
        // -wal, and the newest transactions with it.
        Assert.Equal("database", await File.ReadAllTextAsync(location.FilePath, Ct));
        Assert.Equal("newest transactions", await File.ReadAllTextAsync(location.WalPath, Ct));
        Assert.Equal("index", await File.ReadAllTextAsync(location.ShmPath, Ct));
        Assert.False(File.Exists(moved));
        Assert.False(File.Exists(moved + "-shm"));
    }

    [Fact]
    public async Task The_state_is_moved_aside_with_the_database_last()
    {
        using var dir = new TempDir();
        var location = new DatabaseLocation(dir.Path);
        await File.WriteAllTextAsync(location.FilePath, "database", Ct);
        await File.WriteAllTextAsync(location.WalPath, "newest transactions", Ct);
        var moved = Path.Combine(dir.Path, "klarix.db.unchecked");

        RestoreCommand.MoveStateAside(location, moved);

        Assert.False(File.Exists(location.FilePath));
        Assert.False(File.Exists(location.WalPath));
        Assert.Equal("database", await File.ReadAllTextAsync(moved, Ct));
        Assert.Equal("newest transactions", await File.ReadAllTextAsync(moved + "-wal", Ct));
        Assert.False(File.Exists(moved + "-shm"));
    }

    [Fact]
    public async Task A_verified_import_that_is_not_put_in_place_yet_makes_the_restore_refuse_before_any_change()
    {
        var (kit, backup) = await OldBackupNewDatabaseAsync();
        using var _ = kit;
        await File.WriteAllBytesAsync(kit.Location.ImportReadyPath, [1, 2, 3], Ct);

        var result = await RunAsync(kit, backup.FileName);

        // The next start would publish the import in place of the restored file and silently undo the restore.
        Assert.Equal(1, result.Exit);
        Assert.Contains("klarix.db.import.ready", result.Error);
        Assert.Contains("Die Datenbank wurde nicht verändert.", result.Error);
        Assert.Equal("new", Value(kit.DbFile));
        Assert.Empty(kit.Files(BackupKind.BeforeRestore));
        Assert.True(File.Exists(kit.Location.ImportReadyPath), "the import is left to the operator");
        AssertNothingLeftBehind(kit);
    }
}
