using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Sqlite;

// Npgsql is only needed for the one-time move from PostgreSQL. It may appear only in the two folders of that code, so removing
// the move later is deleting those folders (and the package).
public class NpgsqlConfinementTests
{
    private static readonly string[] AllowedFolders =
    [
        Path.Combine("Data", "Postgres") + Path.DirectorySeparatorChar,
        Path.Combine("Data", "Migrations", "Postgres") + Path.DirectorySeparatorChar,
    ];

    // Files that still name Npgsql and are still being converted. Each entry must still contain Npgsql
    // (the second test), so the list shrinks as soon as a file is clean. Target: empty (reached).
    private static readonly string[] PendingElsewhere = [];

    private static IEnumerable<string> BackendSources()
    {
        var backend = Path.Combine(RepoPaths.Root, "backend");
        return Directory.EnumerateFiles(backend, "*.cs", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(backend, f))
            .Where(f => !f.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
                        !f.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    private static bool NamesNpgsql(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "backend", relative)).Contains("Npgsql", StringComparison.Ordinal);

    [Fact]
    public void Npgsql_appears_only_in_the_PostgreSQL_folders()
    {
        var offenders = BackendSources()
            .Where(f => !AllowedFolders.Any(a => f.StartsWith(a, StringComparison.Ordinal)))
            .Where(f => !PendingElsewhere.Contains(f))
            .Where(NamesNpgsql)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_list_of_pending_files_is_not_stale()
    {
        Assert.All(PendingElsewhere, f => Assert.True(NamesNpgsql(f), $"{f} no longer names Npgsql: remove it from PendingElsewhere."));
    }
}
