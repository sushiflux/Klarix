using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Sqlite;

// Row N1 of the start: a klarix.db that got into place by hand (not by the restore command) may carry a trigger or a view
// that Klarix never creates. Such a file is refused at every start, before anything is migrated or served.
public class ForeignSchemaStartupTests
{
    private static string FileIn(TempDir dir) => Path.Combine(dir.Path, DatabaseLocation.FileName);

    [Theory]
    [InlineData("CREATE TRIGGER pt_backdoor AFTER INSERT ON \"RefreshTokens\" BEGIN UPDATE \"Users\" SET \"Role\" = 'Administrator' WHERE \"Id\" = NEW.\"UserId\"; END;", "Trigger pt_backdoor")]
    [InlineData("CREATE VIEW pt_view AS SELECT \"Username\", \"PasswordHash\" FROM \"Users\";", "Sicht pt_view")]
    public async Task N1_a_database_with_a_trigger_or_view_is_refused_and_left_unchanged(string plant, string described)
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        DatabaseHarness.Sql(FileIn(dir), plant);
        var historyBefore = DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";");

        using var harness = new DatabaseHarness(dir.Path);
        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: Die Datenbank ", line);
        Assert.Contains("enthält Datenbank-Objekte, die Klarix nie anlegt", line);
        Assert.Contains(described, line);
        Assert.Contains("restore", line);
        Assert.Contains("Die Datenbank wurde nicht verändert.", line);
        Assert.Equal(historyBefore, DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));
        Assert.Equal(1L, DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM sqlite_master WHERE type IN ('trigger', 'view');"));
    }

    [Fact]
    public async Task N1_names_from_the_file_are_shortened_and_stripped_of_control_characters_in_the_refusal()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        var longName = "pt_" + new string('x', 100);
        DatabaseHarness.Sql(FileIn(dir), $"CREATE VIEW \"line\nbreak_{longName}\" AS SELECT 1;");

        using var harness = new DatabaseHarness(dir.Path);
        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.DoesNotContain('\n', line);
        Assert.Contains("Sicht line?break_pt_", line);
        Assert.DoesNotContain(longName, line);
    }

    [Fact]
    public async Task N1_a_clean_database_starts_again_after_the_planted_object_is_gone()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);
        DatabaseHarness.Sql(FileIn(dir), "CREATE VIEW pt_view AS SELECT 1;");
        using (var refused = new DatabaseHarness(dir.Path))
            Assert.False(await refused.StartAsync());

        DatabaseHarness.Sql(FileIn(dir), "DROP VIEW pt_view;");

        using var harness = new DatabaseHarness(dir.Path);
        Assert.True(await harness.StartAsync(), string.Join("\n", harness.Log.All));
    }

    // If this fails, a migration now creates a trigger or a view: the start check (N1) and the restore check would refuse every
    // database of this version. Revisit the rule (what is allowed, how it is recognised) before changing this test.
    [Fact]
    public async Task No_SQLite_migration_creates_a_trigger_or_a_view()
    {
        using var dir = new TempDir();
        DatabaseHarness.Prepare(dir.Path);

        await using var context = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite("Data Source=:memory:").Options);
        var all = context.Database.GetMigrations().ToList();
        Assert.NotEmpty(all);
        Assert.Equal((long)all.Count, DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));   // every migration ran

        Assert.Equal(0L, DatabaseHarness.Sql(FileIn(dir), "SELECT COUNT(*) FROM sqlite_master WHERE type IN ('trigger', 'view');"));
    }
}
