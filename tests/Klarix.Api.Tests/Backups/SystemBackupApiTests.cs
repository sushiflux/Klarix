using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Klarix.Api.Tests.Backups;

// The system page API in the real app: the shapes, admin-only, the CSRF header, the rate limit,
// the activity log. The automatic schedule of the test app first fires two minutes after its start; these tests only compare
// numbers with each other, never with a fixed count, so an automatic backup in between cannot upset them.
public class SystemBackupApiTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] OldKeys =
        ["connections", "maxConnections", "activeConnections", "cacheHitRatio", "commits", "rollbacks", "deadlocks", "tempFiles", "startedAt", "dbSize"];

    private async Task<JsonElement> GetJsonAsync(string path, string? language = null)
    {
        using var client = app.Client(bearer: await app.AdminTokenAsync());
        if (language is not null) client.DefaultRequestHeaders.Add("Accept-Language", language);
        var response = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.JsonAsync();
    }

    // ---------- shapes ----------

    [Fact]
    public async Task The_connection_is_the_sqlite_file_and_read_only()
    {
        var body = await GetJsonAsync("/api/system/connection");

        Assert.Equal(["file", "provider", "readOnly"], body.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("sqlite", body.GetProperty("provider").GetString());
        Assert.Equal(Path.GetFullPath(app.DatabaseFile), Path.GetFullPath(body.GetProperty("file").GetString()!));
        Assert.True(body.GetProperty("readOnly").GetBoolean());
    }

    [Fact]
    public async Task The_database_statistics_have_the_documented_shape_and_none_of_the_old_keys()
    {
        var body = await GetJsonAsync("/api/system/db-stats");

        Assert.Equal("sqlite", body.GetProperty("provider").GetString());
        Assert.Matches(@"^\d+\.\d+\.\d+", body.GetProperty("sqliteVersion").GetString()!);
        Assert.Equal(Path.GetFullPath(app.DatabaseFile), Path.GetFullPath(body.GetProperty("file").GetString()!));
        Assert.True(body.GetProperty("dbSizeBytes").GetInt64() > 0);
        Assert.True(body.GetProperty("walSizeBytes").GetInt64() >= 0);
        Assert.Equal("wal", body.GetProperty("journalMode").GetString());
        Assert.Equal("full", body.GetProperty("synchronous").GetString());
        Assert.Equal(4096, body.GetProperty("pageSizeBytes").GetInt32());
        Assert.True(body.GetProperty("freePages").GetInt64() >= 0);
        // The start migrated the database and ended with a checkpoint.
        Assert.EndsWith("Z", body.GetProperty("lastCheckpointAt").GetString());

        var backups = body.GetProperty("backups");
        Assert.Equal(Path.GetFullPath(Path.Combine(app.DataPath, "backups")), Path.GetFullPath(backups.GetProperty("folder").GetString()!));
        Assert.True(backups.GetProperty("count").GetInt32() >= 0);
        Assert.False(backups.TryGetProperty("lastError", out _));

        foreach (var old in OldKeys) Assert.False(body.TryGetProperty(old, out _), $"the old key {old} is still there");
        Assert.False(body.TryGetProperty("import", out _), "no import part without a move from PostgreSQL");
        Assert.False(body.TryGetProperty("storageWarning", out _), "no warning on a local disk");
    }

    [Fact]
    public async Task A_manual_backup_answers_201_with_its_shape_and_shows_in_the_list_the_statistics_and_the_activity_log()
    {
        var admin = await app.AdminTokenAsync();
        using var client = app.Client(bearer: admin);

        var response = await client.PostAsync("/api/system/backups", null, Ct);
        var created = await response.JsonAsync();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(["createdAt", "file", "kind", "sizeBytes"], created.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        var file = created.GetProperty("file").GetString()!;
        Assert.Matches(@"^klarix-manual-\d{8}-\d{6}(-\d+)?\.db$", file);
        Assert.Equal("manual", created.GetProperty("kind").GetString());
        Assert.True(created.GetProperty("sizeBytes").GetInt64() > 0);
        Assert.EndsWith("Z", created.GetProperty("createdAt").GetString());
        var onDisk = Path.Combine(app.DataPath, "backups", "manual", file);
        Assert.True(File.Exists(onDisk));
        Assert.Equal(created.GetProperty("sizeBytes").GetInt64(), new FileInfo(onDisk).Length);
        await SqliteBackup.VerifyAsync(onDisk, Ct);

        var list = await GetJsonAsync("/api/system/backups");
        Assert.Equal(["folder", "items"], list.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        var items = list.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(items, i => i.GetProperty("file").GetString() == file && i.GetProperty("kind").GetString() == "manual");
        var times = items.Select(i => i.GetProperty("createdAt").GetDateTime()).ToList();
        Assert.Equal(times.OrderByDescending(t => t).ToList(), times);   // newest first

        var stats = (await GetJsonAsync("/api/system/db-stats")).GetProperty("backups");
        Assert.Equal(items.Count, stats.GetProperty("count").GetInt32());
        var last = stats.GetProperty("last");
        Assert.Equal(items[0].GetProperty("file").GetString(), last.GetProperty("file").GetString());
        Assert.Equal(["createdAt", "file", "kind", "sizeBytes"], last.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

        var log = await GetJsonAsync("/api/activity-log?action=BackupCreated");
        var entry = log.GetProperty("items").EnumerateArray().First(e => e.GetProperty("detail").GetString()!.StartsWith(file + ", ", StringComparison.Ordinal));
        Assert.Equal("Admin", entry.GetProperty("category").GetString());
        Assert.Matches(@"^klarix-manual-.*\.db, \d+(\.\d)? MB$", entry.GetProperty("detail").GetString()!);
        Assert.Equal(KlarixApp.AdminUser, entry.GetProperty("username").GetString());
    }

    // ---------- who may ----------

    [Fact]
    public async Task Only_administrators_may_use_the_system_and_backup_endpoints()
    {
        var admin = await app.AdminTokenAsync();
        var name = "plain" + Guid.NewGuid().ToString("N")[..6];
        await ApiHelpers.CreateUserAsync(app, admin, name);
        var token = (await ApiHelpers.LoginAsync(app, name)).Token;
        using var user = app.Client(bearer: token);
        using var anonymous = app.Client();

        foreach (var path in new[] { "/api/system/connection", "/api/system/db-stats", "/api/system/backups" })
        {
            await (await user.GetAsync(path, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.admin_required");
            await (await anonymous.GetAsync(path, Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }
        await (await user.PostAsync("/api/system/backups", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "auth.admin_required");
        await (await anonymous.PostAsync("/api/system/backups", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task Creating_a_backup_without_the_csrf_header_is_refused_and_makes_no_file()
    {
        var admin = await app.AdminTokenAsync();
        var before = Directory.Exists(Path.Combine(app.DataPath, "backups", "manual")) ? Directory.GetFiles(Path.Combine(app.DataPath, "backups", "manual"), "*.db").Length : 0;
        using var client = app.Client(csrf: false, bearer: admin);

        await (await client.PostAsync("/api/system/backups", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, "csrf_header_missing");

        var after = Directory.Exists(Path.Combine(app.DataPath, "backups", "manual")) ? Directory.GetFiles(Path.Combine(app.DataPath, "backups", "manual"), "*.db").Length : 0;
        Assert.Equal(before, after);
    }

    [Fact]
    public async Task A_backup_step_up_is_not_needed_and_the_endpoints_share_the_sensitive_rate_limit()
    {
        var admin = await app.AdminTokenAsync();
        var ip = KlarixApp.RandomIp();
        using var client = app.Client(remoteIp: ip, bearer: admin);

        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/system/backups", Ct)).StatusCode);
        var eleventh = await client.PostAsync("/api/system/backups", null, Ct);

        await eleventh.ShouldBeErrorAsync(HttpStatusCode.TooManyRequests, "rate_limited");
    }

    // ---------- errors ----------

    [Fact]
    public async Task While_another_backup_runs_a_manual_one_answers_409_backup_busy_in_the_language_of_the_request()
    {
        var admin = await app.AdminTokenAsync();
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var hooks = new SqliteBackupHooks { AfterCopy = async _ => { entered.SetResult(); await release.Task; } };
        var running = SqliteBackup.CreateVerifiedAsync(app.DatabaseFile, Path.Combine(app.DataPath, "held", "held.db"), hooks, Ct);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        try
        {
            using var german = app.Client(bearer: admin);
            using var english = app.Client(bearer: admin);
            english.DefaultRequestHeaders.Add("Accept-Language", "en");

            var de = await (await german.PostAsync("/api/system/backups", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, "backup.busy");
            var en = await (await english.PostAsync("/api/system/backups", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, "backup.busy");

            Assert.Equal("Es läuft bereits eine Sicherung. Versuche es in einer Minute erneut.", de.GetProperty("message").GetString());
            Assert.Equal("A backup is already running. Try again in a minute.", en.GetProperty("message").GetString());
        }
        finally
        {
            release.SetResult();
            await running;
        }
    }

    [Fact]
    public void Disk_space_and_busy_are_conflicts_and_every_other_failure_is_a_server_error()
    {
        Assert.Equal(409, BackupErrors.Status("backup.busy"));
        Assert.Equal(409, BackupErrors.Status("backup.disk_space"));
        Assert.Equal(500, BackupErrors.Status("backup.failed"));
    }

    [Fact]
    public void The_error_id_in_a_failure_is_the_one_the_answer_shows()
    {
        var wrapped = BackupErrors.Wrap(new IOException("disk on fire"));

        var id = BackupErrors.ErrorIdOf(wrapped);

        Assert.NotNull(id);
        Assert.Matches("^[0-9A-F]{10}$", id);
        Assert.Contains(id, wrapped.UserMessage.In(Klarix.Api.Localization.UiLanguage.De));
        Assert.Contains(id, wrapped.UserMessage.In(Klarix.Api.Localization.UiLanguage.En));
        Assert.Same(wrapped, BackupErrors.Wrap(wrapped));
    }
}

// The part of the system page that depends on what the move from PostgreSQL left behind and on where the data folder lies;
// own app, because these tests change what the statistics show.
public class SystemImportAndStorageApiTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> StatsAsync()
    {
        using var client = app.Client(bearer: await app.AdminTokenAsync());
        var response = await client.GetAsync("/api/system/db-stats", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.JsonAsync();
    }

    [Fact]
    public async Task The_move_from_postgresql_shows_with_its_numbers_and_the_comparison_result_only_when_there_was_one()
    {
        const string record = """
            {"schema":1,"importedAt":"2026-12-05T09:58:01Z","appVersion":"v2026.12.1",
             "source":{"host":"192.0.2.10","port":5432,"database":"klarix","user":"klarix"},
             "tables":[{"name":"Accounts","rows":3,"sha256":"aa"},{"name":"Users","rows":2,"sha256":"bb"}],
             "totalRows":18234,"totalSha256":"cc","reimportToken":null,"firstStartCompletedAt":null,"activityLogged":true}
            """;
        await app.ExecuteSqlAsync($"INSERT OR REPLACE INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ('database.import', '{record.Replace("'", "''")}');");
        var comparison = app.Services.GetRequiredService<ImportComparisonState>();
        comparison.PostgresUnchanged = null;

        var without = (await StatsAsync()).GetProperty("import");
        Assert.Equal("2026-12-05T09:58:01Z", without.GetProperty("importedAt").GetString());
        Assert.Equal("192.0.2.10:5432/klarix", without.GetProperty("source").GetString());
        Assert.Equal(2, without.GetProperty("tables").GetInt32());
        Assert.Equal(18234, without.GetProperty("rows").GetInt64());
        Assert.False(without.TryGetProperty("postgresUnchanged", out _));

        comparison.PostgresUnchanged = true;
        Assert.True((await StatsAsync()).GetProperty("import").GetProperty("postgresUnchanged").GetBoolean());
        comparison.PostgresUnchanged = false;
        Assert.False((await StatsAsync()).GetProperty("import").GetProperty("postgresUnchanged").GetBoolean());
    }

    [Fact]
    public async Task A_network_or_fuse_data_folder_shows_as_a_storage_warning()
    {
        var check = app.Services.GetRequiredService<StorageLocationCheck>();
        var mountInfo = $"36 25 0:30 / / rw - ext4 /dev/sda1 rw\n80 36 0:44 / {app.DataPath.Replace('\\', '/')} rw - fuse.shfs shfs rw\n";
        try
        {
            check.Run(app.DataPath, mountInfo);
            Assert.Equal("fuse.shfs", (await StatsAsync()).GetProperty("storageWarning").GetString());
        }
        finally
        {
            check.Run(app.DataPath, "36 25 0:30 / / rw - ext4 /dev/sda1 rw\n");
        }
        Assert.False((await StatsAsync()).TryGetProperty("storageWarning", out _));
    }
}

// A backup folder in which nothing can be written ("manual" and "auto" are files): the failures of the API and of the schedule.
public sealed class BlockedBackupApp() : KlarixApp([])
{
    protected override Task<IReadOnlyDictionary<string, string>> BeforeStartAsync(string dataPath)
    {
        var root = Path.Combine(dataPath, "blocked-backups");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "manual"), "in the way");
        File.WriteAllText(Path.Combine(root, "auto"), "in the way");
        return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["BACKUP_PATH"] = root });
    }
}

public class BlockedBackupApiTests(BlockedBackupApp app) : IClassFixture<BlockedBackupApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_backup_that_cannot_be_written_answers_500_with_one_error_id_in_the_text_and_the_body()
    {
        var admin = await app.AdminTokenAsync();
        using var client = app.Client(bearer: admin);
        using var english = app.Client(bearer: admin);
        english.DefaultRequestHeaders.Add("Accept-Language", "en");

        var body = await (await client.PostAsync("/api/system/backups", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.InternalServerError, "backup.failed");
        var errorId = body.GetProperty("errorId").GetString()!;
        Assert.Equal($"Die Sicherung ist fehlgeschlagen (Fehler-ID {errorId}). Die Einzelheiten stehen im Server-Log.", body.GetProperty("message").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("details").GetString()));   // the raw cause, for the administrator only

        var en = await (await english.PostAsync("/api/system/backups", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.InternalServerError, "backup.failed");
        Assert.Equal($"The backup failed (error ID {en.GetProperty("errorId").GetString()}). The details are in the server log.", en.GetProperty("message").GetString());
        Assert.Equal("ok", await app.ScalarAsync("PRAGMA integrity_check;"));
    }

    [Fact]
    public async Task A_failed_automatic_backup_shows_as_lastError_in_both_languages()
    {
        var admin = await app.AdminTokenAsync();
        var backups = app.Services.GetRequiredService<DatabaseBackupService>();

        var result = await backups.RunAutomaticAsync(Ct);
        Assert.Equal(AutomaticBackupResult.Failed, result);

        using var german = app.Client(bearer: admin);
        using var english = app.Client(bearer: admin);
        english.DefaultRequestHeaders.Add("Accept-Language", "en");
        var de = (await (await german.GetAsync("/api/system/db-stats", Ct)).JsonAsync()).GetProperty("backups").GetProperty("lastError");
        var en = (await (await english.GetAsync("/api/system/db-stats", Ct)).JsonAsync()).GetProperty("backups").GetProperty("lastError");

        Assert.Equal(["at", "code", "message"], de.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("backup.failed", de.GetProperty("code").GetString());
        Assert.Matches(@"^Die Sicherung ist fehlgeschlagen \(Fehler-ID [0-9A-F]{10}\)\.", de.GetProperty("message").GetString()!);
        Assert.Matches(@"^The backup failed \(error ID [0-9A-F]{10}\)\.", en.GetProperty("message").GetString()!);
        Assert.EndsWith("Z", de.GetProperty("at").GetString());
        Assert.Equal("blocked-backups", Path.GetFileName((await (await german.GetAsync("/api/system/db-stats", Ct)).JsonAsync()).GetProperty("backups").GetProperty("folder").GetString()!));
    }
}
