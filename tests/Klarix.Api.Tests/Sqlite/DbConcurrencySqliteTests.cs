using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Sqlite;

// SQLite's answers to races are recognized: a UNIQUE/PRIMARY KEY violation is "name taken" (409), BUSY/LOCKED is retried and
// then a 409 conflict - never a 500.
public class DbConcurrencySqliteTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_real_unique_violation_of_SQLite_is_recognized()
    {
        using var db = new SqliteDb();
        db.AddUser("same-name");

        var ex = Assert.Throws<DbUpdateException>(() => db.AddUser("same-name"));

        var sqlite = Assert.IsType<SqliteException>(ex.InnerException);
        Assert.Equal((19, 2067), (sqlite.SqliteErrorCode, sqlite.SqliteExtendedErrorCode));
        Assert.True(DbConcurrency.IsUniqueViolation(ex));
        Assert.False(DbConcurrency.IsSerializationFailure(ex));
    }

    [Fact]
    public void A_primary_key_violation_counts_as_unique_violation()
    {
        using var db = new SqliteDb();
        db.Add(new SystemSetting { Key = "k", Value = "1" });

        var ex = Assert.Throws<DbUpdateException>(() => db.Add(new SystemSetting { Key = "k", Value = "2" }));

        Assert.True(DbConcurrency.IsUniqueViolation(ex));
    }

    [Theory]
    [InlineData(5, 5, true)]       // SQLITE_BUSY
    [InlineData(6, 6, true)]       // SQLITE_LOCKED
    [InlineData(517, 517, true)]   // SQLITE_BUSY_SNAPSHOT (extended code, primary 5)
    [InlineData(19, 2067, false)]  // UNIQUE: not a serialization failure
    [InlineData(1, 1, false)]
    public void Busy_and_locked_are_serialization_failures(int code, int extended, bool expected)
    {
        var ex = new InvalidOperationException("wrapped", new SqliteException("test", code, extended));
        Assert.Equal(expected, DbConcurrency.IsSerializationFailure(ex));
    }

    [Theory]
    [InlineData(19, 787)]    // FOREIGN KEY
    [InlineData(19, 1299)]   // NOT NULL
    [InlineData(5, 5)]
    public void Other_constraint_errors_are_no_unique_violation(int code, int extended)
    {
        Assert.False(DbConcurrency.IsUniqueViolation(new SqliteException("test", code, extended)));
    }

    [Fact]
    public async Task Two_simultaneous_users_with_the_same_name_give_one_success_and_one_409_never_500()
    {
        var admin = await app.AdminTokenAsync();
        var stepUp = await app.StepUpAsync(admin);
        var name = "race-" + Guid.NewGuid().ToString("N")[..8];

        async Task<HttpResponseMessage> Create()
        {
            using var client = app.Client(bearer: admin);
            client.DefaultRequestHeaders.Add(StepUpService.HeaderName, stepUp);
            return await client.PostAsJsonAsync("/api/users",
                new { username = name, password = ApiHelpers.UserPassword, displayName = name, email = "", role = "Benutzer", mustChangePassword = false }, Ct);
        }

        var responses = await Task.WhenAll(Create(), Create());

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order().ToArray());
        await responses.Single(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBeErrorAsync(HttpStatusCode.Conflict, "user.username_taken");
        Assert.Equal(1L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"Users\" WHERE \"Username\" = '{name}'"));
    }

    [Fact]
    public async Task Two_simultaneous_first_setups_create_exactly_one_administrator()
    {
        await using var fresh = new DefaultApp();
        await fresh.InitializeAsync();
        var code = (await File.ReadAllTextAsync(Path.Combine(fresh.DataPath, SetupCodeService.FileName), Ct)).Trim();

        async Task<HttpResponseMessage> Setup(string username)
        {
            using var client = fresh.Client();
            return await client.PostAsJsonAsync("/api/auth/setup",
                new { username, password = KlarixApp.AdminPassword, displayName = username, setupCode = code }, Ct);
        }

        var responses = await Task.WhenAll(Setup("first-a"), Setup("first-b"));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order().ToArray());
        await responses.Single(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBeErrorAsync(HttpStatusCode.Conflict, "setup.already_done");
        Assert.Equal(1L, await fresh.ScalarAsync("SELECT COUNT(*) FROM \"Users\""));
    }
}

// The write lock of SQLite is taken by the BEGIN of the transaction: a writer that waits longer than the busy timeout fails
// there, and that failure is retried and then reported as a concurrent change, like any other.
public sealed class DbConcurrencyBusyTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TempDir _dir = new();
    private string DbFile => Path.Combine(_dir.Path, "busy.db");

    // A file database with a busy timeout of one second (the app's is 30), made through the real migrations.
    private string Connection => $"Data Source={DbFile};Default Timeout=1;Pooling=False";

    public DbConcurrencyBusyTests()
    {
        using var db = Context();
        db.Database.Migrate();
    }

    private AppDbContext Context() =>
        new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite(Connection, SqliteConnections.ConfigureProvider).Options);

    private sealed class Factory(DbConcurrencyBusyTests owner) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => owner.Context();
    }

    private SqliteConnection HoldWriteLock()
    {
        var holder = new SqliteConnection(Connection);
        holder.Open();
        using var begin = holder.CreateCommand();
        begin.CommandText = "BEGIN IMMEDIATE;";
        begin.ExecuteNonQuery();
        return holder;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _dir.Dispose();
    }

    [Fact]
    public async Task A_writer_that_never_gets_the_lock_ends_as_a_concurrent_change_and_not_as_a_raw_database_error()
    {
        using var holder = HoldWriteLock();

        var failure = await Assert.ThrowsAsync<DbConcurrency.ConcurrentChangeException>(() =>
            DbConcurrency.RunSerializableAsync(new Factory(this), _ => Task.FromResult(1), attempts: 2));

        Assert.True(DbConcurrency.IsSerializationFailure(failure));
    }

    [Fact]
    public async Task A_writer_that_waits_for_the_lock_is_retried_and_goes_through_once_it_is_free()
    {
        var holder = HoldWriteLock();
        // Longer than one busy timeout, so the first attempt fails at the BEGIN and a later one succeeds.
        var release = Task.Run(async () => { await Task.Delay(TimeSpan.FromMilliseconds(1500), Ct); holder.Dispose(); }, Ct);

        var result = await DbConcurrency.RunSerializableAsync(new Factory(this), async db =>
        {
            db.SystemSettings.Add(new SystemSetting { Key = "busy.retry", Value = "ok" });
            await db.SaveChangesAsync(Ct);
            return 7;
        });
        await release;

        Assert.Equal(7, result);
        using var check = Context();
        Assert.Equal("ok", check.SystemSettings.Single(s => s.Key == "busy.retry").Value);
    }
}
