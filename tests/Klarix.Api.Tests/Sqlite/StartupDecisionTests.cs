using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Sqlite;

// The decision table of the start: every row R0-R11 once, in a data folder of its own. The move
// from PostgreSQL is replaced by a fake that records what was asked of it.
public class StartupDecisionTests
{
    private const string MigrationFromTheFuture = "29991231000000_FromTheFuture";

    private static string FileIn(TempDir dir) => Path.Combine(dir.Path, DatabaseLocation.FileName);
    private static string MarkerIn(TempDir dir) => Path.Combine(dir.Path, DatabaseLocation.MarkerFileName);

    private static void SetImportRecord(string file, string json) =>
        DatabaseHarness.Sql(file, "INSERT INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ('database.import', $v);", ("$v", json));

    [Fact]
    public async Task R0_a_second_process_on_the_same_data_folder_is_refused()
    {
        using var dir = new TempDir();
        using var other = new SingleInstanceLock(new DatabaseLocation(dir.Path));
        Assert.True(other.TryAcquire());

        using var harness = new DatabaseHarness(dir.Path);
        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: Ein anderer Klarix-Prozess nutzt den Datenordner", line);
        Assert.Contains("klarix.lock", line);
        Assert.False(File.Exists(FileIn(dir)));
    }

    [Fact]
    public async Task R1_leftovers_of_an_interrupted_move_are_removed()
    {
        using var dir = new TempDir();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "klarix.db.import.tmp"), "half", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "klarix.db.import.tmp-journal"), "half", TestContext.Current.CancellationToken);

        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());

        Assert.False(File.Exists(Path.Combine(dir.Path, "klarix.db.import.tmp")));
        Assert.False(File.Exists(Path.Combine(dir.Path, "klarix.db.import.tmp-journal")));
        Assert.Contains("Reste einer abgebrochenen Übernahme entfernt: klarix.db.import.tmp, klarix.db.import.tmp-journal.", harness.Log.All.Single(l => l.Contains("Reste")));
    }

    [Fact]
    public async Task R2_a_verified_copy_that_was_not_renamed_yet_is_published_first()
    {
        using var source = new TempDir();
        DatabaseHarness.Prepare(source.Path);
        using var dir = new TempDir();
        var ready = Path.Combine(dir.Path, "klarix.db.import.ready");
        File.Copy(FileIn(source), ready);
        var importer = new FakeImporter { OnFinishPublish = () => File.Move(ready, FileIn(dir)) };

        using var harness = new DatabaseHarness(dir.Path, importer: importer);
        Assert.True(await harness.StartAsync());

        Assert.Equal(["finish", "after-migration"], importer.Calls);
        Assert.True(File.Exists(FileIn(dir)));
    }

    [Fact]
    public async Task R3_a_database_of_a_newer_version_is_refused_and_left_unchanged()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        DatabaseHarness.Sql(FileIn(dir), $"INSERT INTO \"__EFMigrationsHistory\" VALUES ('{MigrationFromTheFuture}', '99.0.0');");

        using var harness = new DatabaseHarness(dir.Path);
        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: Die Datenbank ", line);
        Assert.Contains($"(Migration {MigrationFromTheFuture} ist hier unbekannt)", line);
        Assert.Equal(2L, DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));
    }

    [Fact]
    public async Task R4_a_new_reimport_token_asks_for_a_new_move()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        SetImportRecord(FileIn(dir), """{ "schema": 1, "reimportToken": "2026-12-01" }""");
        var importer = new FakeImporter();

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?>
        {
            ["DB_HOST"] = "192.0.2.10",
            [DatabaseStartup.ReimportVariable] = "2026-12-05",
        }, importer);
        Assert.True(await harness.StartAsync());

        Assert.Equal(["reimport:2026-12-05", "after-migration"], importer.Calls);
    }

    [Fact]
    public async Task R5_a_moved_database_is_compared_with_PostgreSQL_while_DB_HOST_is_set()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        SetImportRecord(FileIn(dir), """{ "schema": 1, "reimportToken": "2026-12-05" }""");
        var importer = new FakeImporter();

        // The same token as stored: no new move, only the comparison.
        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?>
        {
            ["DB_HOST"] = "192.0.2.10",
            [DatabaseStartup.ReimportVariable] = "2026-12-05",
        }, importer);
        Assert.True(await harness.StartAsync());

        Assert.Equal(["compare", "after-migration"], importer.Calls);
    }

    [Fact]
    public async Task R5_a_failed_comparison_stops_the_start()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        SetImportRecord(FileIn(dir), """{ "schema": 1, "reimportToken": null }""");
        var importer = new FakeImporter { Answer = PostgresImportResult.Failed };

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { ["DB_HOST"] = "192.0.2.10" }, importer);
        Assert.False(await harness.StartAsync());

        Assert.Equal(["compare"], importer.Calls);
    }

    [Fact]
    public async Task R6_DB_HOST_next_to_a_database_that_was_not_moved_is_ignored_with_a_warning()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        var importer = new FakeImporter();

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { ["DB_HOST"] = "192.0.2.10" }, importer);
        Assert.True(await harness.StartAsync());

        Assert.Equal(["after-migration"], importer.Calls);
        Assert.Contains(harness.Log.Lines(Microsoft.Extensions.Logging.LogLevel.Warning),
            l => l.StartsWith("DB_HOST ist gesetzt, wird aber ignoriert: die Daten liegen bereits in ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task R7_an_existing_database_starts_normally_and_gets_its_marker_back()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        DatabaseHarness.Sql(FileIn(dir), "INSERT INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ('test.kept', 'yes');");
        File.Delete(MarkerIn(dir));

        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());

        Assert.Equal("yes", DatabaseHarness.Sql(FileIn(dir), "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = 'test.kept';"));
        Assert.Equal(DatabaseMarker.KindNew, DatabaseMarker.Read(MarkerIn(dir))!.Kind);
        Assert.DoesNotContain(harness.Log.All, l => l.Contains("Neue Datenbank angelegt"));
    }

    [Fact]
    public async Task R8_a_missing_database_next_to_its_marker_is_refused_instead_of_starting_empty()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        foreach (var f in Directory.GetFiles(dir.Path, "klarix.db*")) File.Delete(f);

        using var harness = new DatabaseHarness(dir.Path);
        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: Die Datenbankdatei ", line);
        Assert.Contains("fehlt, obwohl in diesem Datenordner schon eine Klarix-Datenbank war (new, angelegt am ", line);
        Assert.Contains("klarix-database.json löschen", line);
        Assert.False(File.Exists(FileIn(dir)));
    }

    [Fact]
    public async Task R9_without_a_database_and_with_DB_HOST_the_data_is_moved_from_PostgreSQL()
    {
        using var source = new TempDir();
        DatabaseHarness.Prepare(source.Path);
        using var dir = new TempDir();
        var importer = new FakeImporter { OnImport = () => File.Copy(FileIn(source), FileIn(dir)) };

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { ["DB_HOST"] = "192.0.2.10" }, importer);
        Assert.True(await harness.StartAsync());

        Assert.Equal(["import", "after-migration"], importer.Calls);
        Assert.DoesNotContain(harness.Log.All, l => l.Contains("Neue Datenbank angelegt"));
    }

    [Fact]
    public async Task R9_PostgreSQL_without_Klarix_data_gives_a_new_database()
    {
        using var dir = new TempDir();
        var importer = new FakeImporter { Answer = PostgresImportResult.NoKlarixData };

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { ["DB_HOST"] = "192.0.2.10" }, importer);
        Assert.True(await harness.StartAsync());

        Assert.Equal(["import", "after-migration"], importer.Calls);
        Assert.True(File.Exists(FileIn(dir)));
        Assert.Equal(DatabaseMarker.KindNew, DatabaseMarker.Read(MarkerIn(dir))!.Kind);
    }

    [Fact]
    public async Task R9_a_failed_move_stops_the_start_without_a_database()
    {
        using var dir = new TempDir();
        var importer = new FakeImporter { Answer = PostgresImportResult.Failed };

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { ["DB_HOST"] = "192.0.2.10" }, importer);
        Assert.False(await harness.StartAsync());

        Assert.False(File.Exists(FileIn(dir)));
        Assert.False(File.Exists(MarkerIn(dir)));
    }

    [Theory]
    [InlineData("keys/key-0f8fad5b-d9cb-469f-a165-70867728950e.xml", null)]
    [InlineData("klarix_secrets.env", null)]
    [InlineData("fluxo_secrets.env", null)]
    public async Task R10_an_existing_installation_without_database_and_DB_HOST_is_refused(string trace, string? secretsCreated)
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, trace);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { [DatabaseStartup.SecretsCreatedVariable] = secretsCreated });
        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: In ", line);
        Assert.Contains($"liegt eine bestehende Klarix-Installation ({trace}), aber noch keine klarix.db", line);
        Assert.Contains("KLARIX_NEW_DATABASE=1", line);
        Assert.False(File.Exists(FileIn(dir)));
    }

    [Theory]
    [InlineData("keys/key-0f8fad5b-d9cb-469f-a165-70867728950e.xml", DatabaseStartup.NewDatabaseVariable)]
    [InlineData("klarix_secrets.env", DatabaseStartup.NewDatabaseVariable)]
    // A secrets file written by this very start (the entrypoint says so) is no trace of an earlier installation.
    [InlineData("klarix_secrets.env", DatabaseStartup.SecretsCreatedVariable)]
    public async Task R10_does_not_apply_to_a_deliberate_new_start_or_a_secrets_file_of_this_start(string trace, string variable)
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, trace);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { [variable] = "1" });
        Assert.True(await harness.StartAsync());

        Assert.True(File.Exists(FileIn(dir)));
    }

    [Fact]
    public async Task R11_an_empty_data_folder_gets_a_new_database_in_WAL_mode()
    {
        using var dir = new TempDir();

        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());

        Assert.True(File.Exists(FileIn(dir)));
        Assert.Equal("wal", DatabaseHarness.Sql(FileIn(dir), "PRAGMA journal_mode;"));
        Assert.Equal(1L, DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));
        var marker = DatabaseMarker.Read(MarkerIn(dir))!;
        Assert.Equal((1, DatabaseMarker.KindNew), (marker.Schema, marker.Kind));
        Assert.Contains(harness.Log.All, l => l.Contains("Neue Datenbank angelegt: " + FileIn(dir)));
        Assert.Empty(harness.Critical);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(SecureFiles.OwnerOnly, File.GetUnixFileMode(FileIn(dir)));
            Assert.Equal(SecureFiles.OwnerOnly, File.GetUnixFileMode(MarkerIn(dir)));
        }
    }

    [Fact]
    public async Task A_second_start_on_the_same_folder_changes_nothing()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        var created = DatabaseMarker.Read(MarkerIn(dir))!.CreatedAt;

        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync());

        Assert.Equal(created, DatabaseMarker.Read(MarkerIn(dir))!.CreatedAt);
        Assert.Empty(harness.Critical);
        Assert.False(Directory.Exists(Path.Combine(dir.Path, "backups")));   // nothing pending, so no backup before migration
    }

    [Fact]
    public async Task The_backup_before_migration_is_a_verified_copy_named_after_the_first_pending_migration()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        DatabaseHarness.Sql(FileIn(dir), "INSERT INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ('test.kept', 'yes');");

        using var harness = new DatabaseHarness(dir.Path);
        var startup = harness.Services.GetRequiredService<DatabaseStartup>();
        Assert.True(await startup.BackupBeforeMigrationAsync(["20991231000000_Next", "20991231000001_After"], TestContext.Current.CancellationToken));

        var backup = Assert.Single(Directory.GetFiles(Path.Combine(dir.Path, "backups", "before-migration"), "*.db"));
        Assert.Matches(@"klarix-before-20991231000000_Next-\d{8}-\d{6}\.db$", backup);
        Assert.Equal("yes", DatabaseHarness.Sql(backup, "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = 'test.kept';"));
        Assert.True(File.Exists(backup + ".sha256"));
        Assert.Contains(harness.Log.All, l => l.Contains("Sicherung angelegt und geprüft: "));
    }

    [Fact]
    public async Task Without_its_backup_no_migration_runs()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        var blocked = Path.Combine(dir.Path, "not-a-folder");
        await File.WriteAllTextAsync(blocked, "x", TestContext.Current.CancellationToken);

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?> { [DatabaseLocation.BackupPathVariable] = blocked });
        var startup = harness.Services.GetRequiredService<DatabaseStartup>();
        Assert.False(await startup.BackupBeforeMigrationAsync(["20991231000000_Next"], TestContext.Current.CancellationToken));

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: Die Sicherung vor der Datenbank-Aktualisierung (1 Migrationen) ist fehlgeschlagen: ", line);
        Assert.EndsWith("Die Datenbank wurde nicht verändert.", line);
    }

    [Fact]
    public async Task A_file_that_is_no_database_stops_the_start_with_an_error_id()
    {
        using var dir = new TempDir();
        await File.WriteAllTextAsync(FileIn(dir), "this is not a database, just text of some length to look like a header", TestContext.Current.CancellationToken);

        using var harness = new DatabaseHarness(dir.Path);
        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: Die Datenbank ", line);
        Assert.Matches("Fehler-ID [0-9A-F]{10}\\.$", line);
    }

    [Fact]
    public async Task Old_database_settings_are_named_in_the_log()
    {
        using var dir = new TempDir();

        using var harness = new DatabaseHarness(dir.Path, new Dictionary<string, string?>
        {
            ["DB_PROVIDER"] = "postgres",
            ["ConnectionStrings:DefaultConnection"] = "Host=192.0.2.10;Database=klarix",
        });
        Assert.True(await harness.StartAsync());

        Assert.Contains(harness.Log.All, l => l.Contains("DB_PROVIDER=postgres wird nicht mehr gebraucht und ignoriert"));
        Assert.Contains(harness.Log.All, l => l.Contains("ConnectionStrings:DefaultConnection wird nicht mehr gelesen"));
    }
}
