using Klarix.Api.Data.Postgres;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Import;

// The real PostgreSQL source (Npgsql) against an address where nothing listens: needs no server, so it runs everywhere. The
// start stops with the documented line, nothing is left in the data folder and the password appears nowhere.
public class PostgresSourceOfflineTests
{
    [Fact]
    public async Task A_PostgreSQL_address_where_nothing_listens_stops_the_start_with_the_documented_line()
    {
        using var dir = new TempDir();
        using var harness = new ImportHarness(dir.Path, new PostgresSourceFactory(), new Dictionary<string, string?>
        {
            ["DB_HOST"] = "127.0.0.1",
            ["DB_PORT"] = "1",
        });

        Assert.False(await harness.StartAsync());

        var line = Assert.Single(harness.Critical);
        Assert.StartsWith("Start abgebrochen: Die Übernahme aus PostgreSQL (127.0.0.1:1/klarix) ist fehlgeschlagen: PostgreSQL ist nicht erreichbar (", line);
        Assert.DoesNotContain(ImportHarness.Password, harness.AllText);
        // No database, no half-written copy, no marker.
        Assert.Equal([], Directory.EnumerateFiles(dir.Path).Select(Path.GetFileName)
            .Where(n => n!.StartsWith("klarix.db", StringComparison.Ordinal) || n == "klarix-database.json"));
    }
}
