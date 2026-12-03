using System.Text;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Tests.Fakes;
using Microsoft.Data.Sqlite;

namespace Klarix.Updater.Tests;

// The "db" verbs on real SQLite files in temporary folders (what the helper container runs against /data and /backups).
// The database is an invented miniature of the app's: an EF history table, two tables with a foreign key, made-up rows.
public sealed class SqliteFilesTests : IDisposable
{
    private const string Backup = "klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.db";
    private const string Stamp = "20261201140500";
    private const string Failed = "klarix.db.failed-" + Stamp;

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("klarix-sqlite-test-");
    private string DataDir => Path.Combine(_root.FullName, "data");
    private string BackupDir => Path.Combine(_root.FullName, "backups");
    private string Db => Path.Combine(DataDir, "klarix.db");
    private SqliteFiles Files => new(DataDir, BackupDir);

    public SqliteFilesTests()
    {
        SQLitePCL.Batteries_V2.Init();
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(BackupDir);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { _root.Delete(true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static SqliteConnection Open(string path)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        c.Open();
        return c;
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static long Scalar(string path, string sql)
    {
        using var c = Open(path);
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    // klarix.db in WAL mode with `transactions` rows. With keepWal the last rows stay in klarix.db-wal (as after a hard
    // stop of the app): the files are copied while the writing connection is still open.
    private void CreateDatabase(int transactions, bool keepWal = false)
    {
        var source = keepWal ? Path.Combine(_root.FullName, "source.db") : Db;
        using (var c = Open(source))
        {
            Exec(c, "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;");
            Exec(c, """
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
                INSERT INTO "__EFMigrationsHistory" VALUES ('20261101000000_Initial', '11.0.0'), ('20261120000000_Budgets', '11.0.0');
                CREATE TABLE "Accounts" ("Id" INTEGER PRIMARY KEY, "Name" TEXT NOT NULL);
                CREATE TABLE "Transactions" ("Id" INTEGER PRIMARY KEY, "AccountId" INTEGER NOT NULL REFERENCES "Accounts"("Id"), "Amount" TEXT NOT NULL);
                CREATE INDEX "IX_Transactions_AccountId" ON "Transactions" ("AccountId");
                INSERT INTO "Accounts" VALUES (1, 'Girokonto Beispiel'), (2, 'Sparbuch Beispiel');
                """);
            if (keepWal) Exec(c, "PRAGMA wal_autocheckpoint=0;");
            for (var i = 1; i <= transactions; i++)
                Exec(c, $"INSERT INTO \"Transactions\" VALUES ({i}, {1 + i % 2}, '{i * 3}.25');");
            if (keepWal)
            {
                foreach (var suffix in new[] { "", "-wal", "-shm" })
                    using (var input = new FileStream(source + suffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var output = File.Create(Db + suffix))
                        input.CopyTo(output);
            }
        }
        if (keepWal) Assert.True(new FileInfo(Db + "-wal").Length > 0);
    }

    private void AddTransactions(string path, int count)
    {
        using var c = Open(path);
        var first = Scalar(path, "SELECT coalesce(max(\"Id\"), 0) FROM \"Transactions\"") + 1;
        for (var i = 0; i < count; i++) Exec(c, $"INSERT INTO \"Transactions\" VALUES ({first + i}, 1, '1.00');");
    }

    private long Count(string path) => Scalar(path, "SELECT count(*) FROM \"Transactions\"");

    private void BackupAndVerify()
    {
        Files.Backup(Backup);
        Files.Verify(Backup);
    }

    // ── inspect, fingerprint ─────────────────────────────────

    [Fact]
    public void Inspect_reports_sizes_free_space_and_leftovers_without_opening_the_database()
    {
        Assert.False(Files.Inspect().DatabaseExists);
        CreateDatabase(12, keepWal: true);
        File.WriteAllText(Path.Combine(DataDir, "klarix.db.failed-20261101120000"), "x");
        File.WriteAllText(Path.Combine(DataDir, "klarix.db.failed-20261101120000-wal"), "x");
        File.WriteAllText(Path.Combine(DataDir, "klarix.db.failed-x"), "not ours");
        using var appLock = new FileStream(Path.Combine(DataDir, "klarix.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        var info = Files.Inspect();   // works while the app holds its lock

        Assert.True(info.DatabaseExists);
        Assert.Equal(new FileInfo(Db).Length, info.DatabaseBytes);
        Assert.True(info.WalBytes > 0);
        Assert.True(info.DataFreeBytes > 0);
        Assert.True(info.BackupsFreeBytes > 0);
        Assert.Equal(["klarix.db.failed-20261101120000", "klarix.db.failed-20261101120000-wal"], info.Leftovers);
    }

    [Fact]
    public void Inspect_names_a_missing_backup_folder_instead_of_a_number()
    {
        Directory.Delete(BackupDir);
        var info = Files.Inspect();
        Assert.Null(info.BackupsFreeBytes);
        Assert.Contains("folder missing", info.BackupsFreeError);
    }

    [Fact]
    public void Fingerprint_lists_migrations_and_hashes_the_schema_not_the_data()
    {
        CreateDatabase(5);
        var before = Files.Fingerprint();
        Assert.Equal(["20261101000000_Initial", "20261120000000_Budgets"], before.Migrations);
        Assert.Matches("^[0-9a-f]{64}$", before.SchemaHash);

        AddTransactions(Db, 3);
        Assert.Equal(before.SchemaHash, Files.Fingerprint().SchemaHash);

        using (var c = Open(Db)) Exec(c, "CREATE TABLE \"E2eMarker\" (\"Id\" INTEGER PRIMARY KEY);");
        Assert.NotEqual(before.SchemaHash, Files.Fingerprint().SchemaHash);
    }

    [Fact]
    public void Every_verb_on_klarix_db_refuses_while_the_app_holds_its_lock()
    {
        CreateDatabase(3);
        using var appLock = new FileStream(Path.Combine(DataDir, "klarix.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal("app_running", Assert.Throws<DatabaseException>(() => Files.Fingerprint()).Reason);
        Assert.Equal("app_running", Assert.Throws<DatabaseException>(() => Files.Backup(Backup)).Reason);
        Assert.False(File.Exists(Path.Combine(BackupDir, Backup + ".tmp")));
        Assert.Equal("app_running", Assert.Throws<DatabaseException>(() => Files.Restore(Backup, Stamp)).Reason);
    }

    [Fact]
    public void Missing_database_file_is_named()
    {
        Assert.Equal("data_file_missing", Assert.Throws<DatabaseException>(() => Files.Fingerprint()).Reason);
        Assert.Equal("data_file_missing", Assert.Throws<DatabaseException>(() => Files.Backup(Backup)).Reason);
    }

    [Theory]
    [InlineData("../klarix.db")]
    [InlineData("klarix.db")]
    [InlineData("klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.dump")]
    [InlineData("/backups/klarix-2026.12.1.0.1-to-2026.12.12.0.88-20261201-140500.db")]
    public void Only_backup_names_of_the_updater_are_accepted(string name)
    {
        CreateDatabase(1);
        Assert.Equal("bad_arguments", Assert.Throws<DatabaseException>(() => Files.Backup(name)).Reason);
        Assert.Equal("bad_arguments", Assert.Throws<DatabaseException>(() => Files.Restore(name, Stamp)).Reason);
    }

    // ── backup, verify ───────────────────────────────────────

    [Fact]
    public void Backup_copies_the_committed_wal_content_into_one_file_and_verify_seals_it()
    {
        CreateDatabase(40, keepWal: true);
        var bytes = Files.Backup(Backup);
        var temp = Path.Combine(BackupDir, Backup + ".tmp");
        Assert.Equal(new FileInfo(temp).Length, bytes);
        Assert.False(File.Exists(temp + "-wal"));
        Assert.Equal(40, Count(temp));

        var check = Files.Verify(Backup);

        var final = Path.Combine(BackupDir, Backup);
        Assert.False(File.Exists(temp));
        Assert.Equal(40 + 2 + 2, check.Rows);   // transactions + accounts + migration rows
        Assert.Equal(3, check.Tables);
        Assert.Equal(2, check.Migrations);
        Assert.Equal(SqliteFiles.Sha256(final), check.Sha256);
        Assert.Equal(check.Sha256 + "  " + Backup + "\n", File.ReadAllText(Path.Combine(BackupDir, Backup + ".sha256")));
        Assert.Equal("delete", ScalarText(final, "PRAGMA journal_mode;"));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(final));
    }

    private static string ScalarText(string path, string sql)
    {
        using var c = Open(path);
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    [Fact]
    public void Verify_refuses_a_copy_whose_rows_differ_and_never_gives_it_the_final_name()
    {
        CreateDatabase(10);
        Files.Backup(Backup);
        using (var c = Open(Path.Combine(BackupDir, Backup + ".tmp"))) Exec(c, "DELETE FROM \"Transactions\" WHERE \"Id\" = 7;");

        var ex = Assert.Throws<DatabaseException>(() => Files.Verify(Backup));

        Assert.Equal("row_counts", ex.Reason);
        Assert.Contains("Transactions", ex.Detail);
        Assert.False(File.Exists(Path.Combine(BackupDir, Backup)));
        Assert.False(File.Exists(Path.Combine(BackupDir, Backup + ".sha256")));
    }

    [Fact]
    public void Verify_refuses_a_copy_with_broken_foreign_keys()
    {
        CreateDatabase(4);
        Files.Backup(Backup);
        using (var c = Open(Path.Combine(BackupDir, Backup + ".tmp"))) Exec(c, "PRAGMA foreign_keys=OFF; UPDATE \"Transactions\" SET \"AccountId\" = 99 WHERE \"Id\" = 1;");
        Assert.Equal("foreign_key_check", Assert.Throws<DatabaseException>(() => Files.Verify(Backup)).Reason);
    }

    [Fact]
    public void Verify_refuses_a_damaged_copy()
    {
        CreateDatabase(200);
        Files.Backup(Backup);
        var temp = Path.Combine(BackupDir, Backup + ".tmp");
        var bytes = File.ReadAllBytes(temp);
        for (var i = 4096; i < Math.Min(bytes.Length, 8192); i++) bytes[i] = 0x5A;   // the second page is garbage
        File.WriteAllBytes(temp, bytes);
        Assert.Equal("integrity_check", Assert.Throws<DatabaseException>(() => Files.Verify(Backup)).Reason);
        Assert.False(File.Exists(Path.Combine(BackupDir, Backup)));
    }

    [Fact]
    public void Verify_never_overwrites_an_existing_backup()
    {
        CreateDatabase(2);
        File.WriteAllText(Path.Combine(BackupDir, Backup), "someone's file");
        Files.Backup(Backup);
        Assert.Equal("backup_exists", Assert.Throws<DatabaseException>(() => Files.Verify(Backup)).Reason);
        Assert.Equal("someone's file", File.ReadAllText(Path.Combine(BackupDir, Backup)));
    }

    // ── restore: safe to repeat at every point ──────────────

    // The state before the restore: the failed version's klarix.db with rows still in its -wal, and the verified backup of
    // the state before the update (30 rows).
    private void PrepareRestore()
    {
        CreateDatabase(30);
        BackupAndVerify();
        File.Delete(Db);
        CreateDatabase(55, keepWal: true);   // the failed version wrote 25 more rows, part of them only in the -wal
    }

    private void AssertRestored()
    {
        Assert.Equal(30, Count(Db));
        Assert.False(File.Exists(Path.Combine(DataDir, SqliteFiles.RollbackTempName)));
        // The failed version's state is kept as one group, readable with everything it wrote (its -wal moved along).
        Assert.True(File.Exists(Path.Combine(DataDir, Failed)));
        Assert.Equal(55, Count(Path.Combine(DataDir, Failed)));
    }

    [Fact]
    public void Restore_puts_the_backup_back_and_keeps_the_failed_state_as_one_group()
    {
        PrepareRestore();
        var outcome = Files.Restore(Backup, Stamp);
        Assert.Equal(new RestoreOutcome(false, Failed), outcome);
        Assert.False(File.Exists(Db + "-wal"));
        AssertRestored();
    }

    // Each case is the folder as a kill after one step of the restore leaves it; the restore run again finishes it.
    [Theory]
    [InlineData("copy_half_written")]
    [InlineData("copy_complete")]
    [InlineData("main_file_moved")]
    [InlineData("main_and_wal_moved")]
    [InlineData("all_moved")]
    public void Restore_finishes_from_every_intermediate_state(string state)
    {
        PrepareRestore();
        var temp = Path.Combine(DataDir, SqliteFiles.RollbackTempName);
        var failed = Path.Combine(DataDir, Failed);
        var backup = Path.Combine(BackupDir, Backup);
        switch (state)
        {
            case "copy_half_written":
                File.WriteAllBytes(temp, File.ReadAllBytes(backup).Take(1000).ToArray());
                break;
            case "copy_complete":
                File.Copy(backup, temp);
                break;
            case "main_file_moved":
                File.Copy(backup, temp);
                File.Move(Db, failed);
                break;
            case "main_and_wal_moved":
                File.Copy(backup, temp);
                File.Move(Db, failed);
                File.Move(Db + "-wal", failed + "-wal");
                break;
            case "all_moved":
                File.Copy(backup, temp);
                File.Move(Db, failed);
                File.Move(Db + "-wal", failed + "-wal");
                File.Move(Db + "-shm", failed + "-shm");
                break;
        }

        var outcome = Files.Restore(Backup, Stamp);

        Assert.False(outcome.AlreadyDone);
        AssertRestored();
        Assert.False(File.Exists(Db + "-wal"));
    }

    // Done once, the old version started again and wrote: a repeated restore (the recovery after a stop in the health
    // check of the way back) changes nothing, so those writes are kept.
    [Fact]
    public void A_repeated_restore_after_the_old_version_wrote_changes_nothing()
    {
        PrepareRestore();
        Files.Restore(Backup, Stamp);
        AddTransactions(Db, 4);

        var again = Files.Restore(Backup, Stamp);

        Assert.True(again.AlreadyDone);
        Assert.Equal(34, Count(Db));
        Assert.Equal(55, Count(Path.Combine(DataDir, Failed)));
    }

    [Fact]
    public void Restore_without_a_database_file_puts_the_backup_in_place_and_is_then_done()
    {
        CreateDatabase(30);
        BackupAndVerify();
        File.Delete(Db);

        Assert.Equal(new RestoreOutcome(false, null), Files.Restore(Backup, Stamp));
        Assert.Equal(30, Count(Db));
        Assert.Equal(new RestoreOutcome(true, null), Files.Restore(Backup, Stamp));
    }

    [Fact]
    public void Restore_refuses_a_backup_that_does_not_match_its_checksum_and_touches_nothing()
    {
        PrepareRestore();
        File.AppendAllText(Path.Combine(BackupDir, Backup), "tampered");

        Assert.Equal("checksum_mismatch", Assert.Throws<DatabaseException>(() => Files.Restore(Backup, Stamp)).Reason);

        Assert.Equal(55, Count(Db));
        Assert.False(File.Exists(Path.Combine(DataDir, Failed)));
        Assert.False(File.Exists(Path.Combine(DataDir, SqliteFiles.RollbackTempName)));
    }

    [Fact]
    public void Restore_refuses_a_backup_without_checksum()
    {
        PrepareRestore();
        File.Delete(Path.Combine(BackupDir, Backup + ".sha256"));
        Assert.Equal("checksum_missing", Assert.Throws<DatabaseException>(() => Files.Restore(Backup, Stamp)).Reason);
        Assert.Equal(55, Count(Db));
    }

    [Fact]
    public void Restore_stops_when_a_companion_would_overwrite_an_archived_one()
    {
        PrepareRestore();
        File.Move(Db, Path.Combine(DataDir, Failed));
        File.WriteAllText(Path.Combine(DataDir, Failed + "-wal"), "an older -wal of the same stamp");
        Assert.Equal("unexpected_state", Assert.Throws<DatabaseException>(() => Files.Restore(Backup, Stamp)).Reason);
        Assert.Equal("an older -wal of the same stamp", File.ReadAllText(Path.Combine(DataDir, Failed + "-wal")));
    }

    [Theory]
    [InlineData("2026120114050")]
    [InlineData("../../etc/x")]
    public void Restore_refuses_a_bad_stamp(string stamp)
    {
        PrepareRestore();
        Assert.Equal("bad_arguments", Assert.Throws<DatabaseException>(() => Files.Restore(Backup, stamp)).Reason);
    }

    // ── seal, prune ──────────────────────────────────────────

    [Fact]
    public void Seal_adds_the_checksum_of_an_intact_copy_and_marks_a_broken_one_unverified()
    {
        CreateDatabase(8);
        BackupAndVerify();
        var final = Path.Combine(BackupDir, Backup);
        var checksum = File.ReadAllText(final + ".sha256");
        File.Delete(final + ".sha256");

        Assert.Equal(new SealOutcome(true, SqliteFiles.Sha256(final)), Files.Seal(Backup));
        Assert.Equal(checksum, File.ReadAllText(final + ".sha256"));
        Assert.Equal(new SealOutcome(true, SqliteFiles.Sha256(final)), Files.Seal(Backup));   // nothing left to do

        File.Delete(final + ".sha256");
        File.WriteAllText(final, "cut off");
        Assert.Equal(new SealOutcome(false, null), Files.Seal(Backup));
        Assert.False(File.Exists(final));
        Assert.True(File.Exists(final + ".unverified"));
        Assert.False(File.Exists(final + ".sha256"));
    }

    [Fact]
    public void Prune_removes_only_the_failed_groups_and_the_restore_copy()
    {
        CreateDatabase(3);
        foreach (var name in new[] { "klarix.db.failed-20261101120000", "klarix.db.failed-20261101120000-wal", "klarix.db.failed-20261101120000-shm",
                     SqliteFiles.RollbackTempName, "klarix.db.failed-other", "klarix-database.json", "notes.txt" })
            File.WriteAllText(Path.Combine(DataDir, name), "x");

        var removed = Files.PruneFailed();

        Assert.Equal(["klarix.db.failed-20261101120000", "klarix.db.failed-20261101120000-shm", "klarix.db.failed-20261101120000-wal",
            SqliteFiles.RollbackTempName], removed);
        Assert.True(File.Exists(Db));
        Assert.True(File.Exists(Path.Combine(DataDir, "klarix.db.failed-other")));
        Assert.True(File.Exists(Path.Combine(DataDir, "klarix-database.json")));
        Assert.True(File.Exists(Path.Combine(DataDir, "notes.txt")));
    }

    // ── the whole chain: SqliteFileStore -> helper command -> DataCommand -> one line of JSON -> parsed ──────────

    // The fake docker runs the helper's command in-process against the temporary folders, so the argument list the store
    // builds is exactly what DataCommand parses, and the JSON DataCommand prints is exactly what the store reads.
    private (SqliteFileStore Store, FakeDocker Docker, DataStoreTarget Target) Chain()
    {
        var docker = new FakeDocker();
        docker.OnRunCaptured = helper =>
        {
            Assert.Equal("/app/klarix-updater", helper.Entrypoint);
            Assert.Equal("db", helper.Command[0]);
            var stdout = new StringWriter();
            var exit = DataCommand.Run(helper.Command.Skip(1).ToList(), Files, stdout);
            return new HelperOutput(exit, stdout.ToString(), "");
        };
        var target = new DataStoreTarget("klarix", Scenario.SelfImage, "1000:1000", Scenario.DataMount, Scenario.BackupsMount);
        return (new SqliteFileStore(docker, new UpdaterOptions()), docker, target);
    }

    [Fact]
    public async Task The_store_runs_every_verb_through_the_helper_and_reads_its_answer()
    {
        PrepareRestore();
        File.Delete(Path.Combine(BackupDir, Backup));
        File.Delete(Path.Combine(BackupDir, Backup + ".sha256"));
        var (store, docker, target) = Chain();

        var info = await store.InspectAsync(target);
        Assert.True(info.DatabaseExists);
        Assert.True(info.WalBytes > 0);
        var fingerprint = await store.FingerprintAsync(target);
        Assert.Equal(2, fingerprint.Migrations.Count);
        await store.BackupAsync(target, Backup);
        var check = await store.VerifyAsync(target, Backup);
        Assert.Equal(55 + 4, check.Rows);
        Assert.Equal(new SealOutcome(true, check.Sha256), await store.SealAsync(target, Backup));
        Assert.Equal(new RestoreOutcome(false, Failed), await store.RestoreAsync(target, Backup, Stamp));
        Assert.Equal(new RestoreOutcome(true, Failed), await store.RestoreAsync(target, Backup, Stamp));
        Assert.Equal(55, Count(Db));
        Assert.Contains(Failed, (await store.InspectAsync(target)).Leftovers);
        Assert.Contains(Failed, await store.PruneFailedAsync(target));
        Assert.Empty((await store.InspectAsync(target)).Leftovers);

        // Before every helper: wait for and remove a left-over one of the same name; then the helper itself.
        Assert.Equal(["wait klarix-updater-db", "rm_forced klarix-updater-db", "run_captured db inspect"], docker.Calls.Take(3));
        Assert.All(docker.Helpers, h =>
        {
            Assert.Equal("klarix-updater-db", h.Name);
            Assert.Equal("1000:1000", h.User);
            Assert.True(h.Tmpfs);
            Assert.False(h.Detach);
            Assert.Equal([Scenario.DataMount, Scenario.BackupsMount], h.Mounts);
        });
    }

    [Fact]
    public async Task An_error_of_the_helper_arrives_with_its_reason()
    {
        CreateDatabase(2);
        var (store, _, target) = Chain();
        using var appLock = new FileStream(Path.Combine(DataDir, "klarix.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var ex = await Assert.ThrowsAsync<DatabaseException>(() => store.BackupAsync(target, Backup));
        Assert.Equal("app_running", ex.Reason);
        Assert.StartsWith("db backup: ", ex.Detail);
    }

    [Theory]
    [InlineData(125, "", "docker: Error response from daemon: No such image", "helper_exit_125")]
    [InlineData(0, "", "", "helper_exit_0")]
    [InlineData(0, "{\"databaseExists\":true}", "", "helper_output")]
    [InlineData(1, "{\"error\":\"../../x\",\"detail\":\"d\"}", "", "helper_error")]
    [InlineData(139, "Segmentation fault", "", "helper_exit_139")]
    public async Task Unexpected_helper_answers_become_a_reason_never_a_result(int exit, string stdout, string stderr, string reason)
    {
        var docker = new FakeDocker { OnRunCaptured = _ => new HelperOutput(exit, stdout, stderr) };
        var store = new SqliteFileStore(docker, new UpdaterOptions());
        var target = new DataStoreTarget("klarix", Scenario.SelfImage, "1000:1000", Scenario.DataMount, Scenario.BackupsMount);
        var ex = await Assert.ThrowsAsync<DatabaseException>(() => store.InspectAsync(target));
        Assert.Equal(reason, ex.Reason);
    }

    [Fact]
    public async Task A_helper_that_is_still_running_is_waited_for_and_never_raced()
    {
        var docker = new FakeDocker { NamedFinishWhenWaited = false };
        docker.RunningNamed.Add("klarix-updater-db");
        var store = new SqliteFileStore(docker, new UpdaterOptions());
        var target = new DataStoreTarget("klarix", Scenario.SelfImage, "1000:1000", Scenario.DataMount, Scenario.BackupsMount);

        Assert.Equal("helper_busy", (await Assert.ThrowsAsync<DatabaseException>(() => store.InspectAsync(target))).Reason);
        Assert.DoesNotContain(docker.Calls, c => c.StartsWith("run_captured", StringComparison.Ordinal) || c.StartsWith("rm_forced", StringComparison.Ordinal));

        // The recovery waits the longest a verb may take, then removes it, whatever it was doing.
        await store.SettleLeftoverHelperAsync("klarix");
        Assert.Equal(["wait klarix-updater-db", "wait klarix-updater-db", "rm_forced klarix-updater-db"], docker.Calls);
        Assert.Empty(docker.RunningNamed);
    }

    [Fact]
    public async Task A_helper_that_times_out_is_removed_so_it_cannot_change_files_later()
    {
        var docker = new FakeDocker();
        docker.FailOn["run_captured"] = () => new DockerException("timeout", "");
        var store = new SqliteFileStore(docker, new UpdaterOptions());
        var target = new DataStoreTarget("klarix", Scenario.SelfImage, "1000:1000", Scenario.DataMount, Scenario.BackupsMount);

        Assert.Equal("helper_timeout", (await Assert.ThrowsAsync<DatabaseException>(() => store.BackupAsync(target, Backup))).Reason);
        Assert.Equal("rm_forced klarix-updater-db", docker.Calls.Last());
    }

    [Fact]
    public void Wrong_arguments_print_a_usage_error_with_exit_code_2()
    {
        var stdout = new StringWriter();
        Assert.Equal(DataCommand.Usage, DataCommand.Run(["restore", Backup], Files, stdout));
        Assert.StartsWith("{\"error\":\"bad_arguments\"", stdout.ToString());
        Assert.Equal(1, stdout.ToString().Count(c => c == '\n'));
    }

    [Fact]
    public void A_sqlite_error_is_mapped_to_a_short_reason()
    {
        File.WriteAllText(Db, new string('x', 5000));   // not a database
        var stdout = new StringWriter();
        Assert.Equal(DataCommand.Failed, DataCommand.Run(["fingerprint"], Files, stdout));
        Assert.Contains("\"error\":\"corrupt\"", stdout.ToString());
        Assert.DoesNotContain("\n", stdout.ToString().TrimEnd('\n', '\r'));
    }
}
