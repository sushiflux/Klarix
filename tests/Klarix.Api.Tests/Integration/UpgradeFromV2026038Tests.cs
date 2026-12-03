using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Klarix.Api.Data;
using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OtpNet;

namespace Klarix.Api.Tests.Integration;

// An installation that runs v2026.0.38 (the last release before the overhaul and the rename) is updated to this build.
// The database is brought to exactly the schema of that release (its migration history is unchanged, the last migration
// it knew is 20260826140324_AddRecurringTransactionEndDate) in PostgreSQL, filled with data the way that release stored it,
// and then the real app starts with DB_* pointing at it: the newer PostgreSQL migrations run there, the data moves into
// klarix.db (SQLite), the credentials are re-encrypted on SQLite, and sign-in, two-factor codes and the old browser session
// (the refresh cookie under its old name) keep working.
public sealed class V2026038App() : KlarixApp(new()
{
    ["Encryption:Key"] = V2026038App.EncryptionKey,
    ["Jwt:Secret"] = TestConfig.RandomSecret(),
})
{
    public const string LastMigrationOfThatRelease = "20260826140324_AddRecurringTransactionEndDate";

    // The Encryption__Key of the old installation. v2026.0.38 generated it with `openssl rand -base64 32` (44 characters,
    // ending in "="); it has to survive the update unchanged, because it also decrypts everything that was stored.
    public static readonly string EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    public static readonly string Password = TestSecrets.Password();

    public const string AdminName = "Anna";
    public const string SameNameOtherCase = "anna";   // allowed by v2026.0.38 (case-sensitive user names)
    public const string Member = "second";

    public static readonly string BankLoginA = "login-" + TestSecrets.Hex(5);
    public static readonly string BankPinA = TestSecrets.Value("pin");
    public static readonly string BankLoginShared = "login-" + TestSecrets.Hex(5);
    public static readonly string BankPinShared = TestSecrets.Value("pin");
    public static readonly string TotpSecret = TestSecrets.TotpSecret();
    public static readonly string RawRefreshToken = TestSecrets.Hex(32);

    // Without a time zone and without a Kind: what the old schema's "timestamp without time zone" columns take as is.
    private static DateTime Now => DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

    // Ids the assertions need, filled while the old state is written.
    public int AdminId { get; private set; }

    // What the old release wrote: AES-CBC, base64(iv | ciphertext), key = SHA-256 of the key string. Built here with
    // the framework directly, not with the code under test.
    private static string LegacyCbc(string plain)
    {
        using var aes = Aes.Create();
        aes.Key = SHA256.HashData(Encoding.UTF8.GetBytes(EncryptionKey));
        aes.GenerateIV();
        var cipher = aes.EncryptCbc(Encoding.UTF8.GetBytes(plain), aes.IV);
        return Convert.ToBase64String(aes.IV.Concat(cipher).ToArray());
    }

    // The PostgreSQL database of the old installation (only with KLARIX_TEST_PG). Never printed: it holds a password.
    private string? _database;
    private string? _target;

    protected override async Task<IReadOnlyDictionary<string, string>> BeforeStartAsync(string dataPath)
    {
        // Without a server the app starts on a new SQLite file; every test skips (or fails in CI) through PgTest.Require().
        if (string.IsNullOrWhiteSpace(PgTest.ConnectionString)) return new Dictionary<string, string>();
        PostgresSession.EnsureSwitch();

        var server = new NpgsqlConnectionStringBuilder(PgTest.ConnectionString);
        _database = "klarix_test_" + Guid.NewGuid().ToString("N")[..12];
        var admin = new NpgsqlConnectionStringBuilder(server.ConnectionString) { Database = "postgres", Pooling = false };
        await using (var conn = new NpgsqlConnection(admin.ConnectionString))
        {
            await conn.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{_database}\"", conn);
            await create.ExecuteNonQueryAsync();
        }

        _target = new NpgsqlConnectionStringBuilder(server.ConnectionString) { Database = _database, Pooling = false }.ConnectionString;

        // Exactly the schema of that release, through the migrations it shipped.
        var options = new DbContextOptionsBuilder<PostgresAppDbContext>().UseNpgsql(_target).Options;
        await using (var db = new PostgresAppDbContext(options))
            await db.GetService<IMigrator>().MigrateAsync(LastMigrationOfThatRelease);

        await using (var c = new NpgsqlConnection(_target))
        {
            await c.OpenAsync();
            await FillAsync(c);
        }

        // The new app starts with DB_* of the old installation: the newer PostgreSQL migrations run, then the move to SQLite.
        return new Dictionary<string, string>
        {
            ["DB_HOST"] = server.Host ?? "127.0.0.1",
            ["DB_PORT"] = server.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["DB_NAME"] = _database,
            ["DB_USER"] = server.Username ?? "postgres",
            ["DB_PASSWORD"] = server.Password ?? "",
        };
    }

    protected override async Task AfterStopAsync()
    {
        if (_database is null || PgTest.ConnectionString is not { } connection) return;
        var admin = new NpgsqlConnectionStringBuilder(connection) { Database = "postgres", Pooling = false };
        await using var conn = new NpgsqlConnection(admin.ConnectionString);
        await conn.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", conn);
        await drop.ExecuteNonQueryAsync();
    }

    /// <summary>Every PostgreSQL migration this build ships (read from the assembly, no connection is opened).</summary>
    public static IReadOnlyList<string> PostgresMigrations()
    {
        using var db = new PostgresAppDbContext(new DbContextOptionsBuilder<PostgresAppDbContext>().UseNpgsql("Host=127.0.0.1").Options);
        return db.Database.GetMigrations().ToList();
    }

    /// <summary>The first column of the first row in the PostgreSQL database of the old installation.</summary>
    public async Task<object?> PostgresScalarAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_target ?? throw new InvalidOperationException("no PostgreSQL source"));
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        return await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private async Task FillAsync(NpgsqlConnection c)
    {
        var passwordHash = BCrypt.Net.BCrypt.HashPassword(Password);

        AdminId = await Insert(c, "Users", ("Username", AdminName), ("DisplayName", "Anna"), ("Email", ""), ("PasswordHash", passwordHash),
            ("Role", "Administrator"), ("CreatedAt", Now), ("CountdownEnabled", false), ("MustChangePassword", false),
            ("PlayDashboardAnimations", true), ("TwoFactorEnabled", false));
        await Insert(c, "Users", ("Username", SameNameOtherCase), ("DisplayName", "anna"), ("Email", ""), ("PasswordHash", passwordHash),
            ("Role", "Benutzer"), ("CreatedAt", Now), ("CountdownEnabled", false), ("MustChangePassword", false),
            ("PlayDashboardAnimations", true), ("TwoFactorEnabled", false));
        var member = await Insert(c, "Users", ("Username", Member), ("DisplayName", "Second"), ("Email", ""), ("PasswordHash", passwordHash),
            ("Role", "Benutzer"), ("CreatedAt", Now), ("CountdownEnabled", false), ("MustChangePassword", false),
            ("PlayDashboardAnimations", true), ("TwoFactorEnabled", true), ("TwoFactorSecret", LegacyCbc(TotpSecret)));

        var category = await Insert(c, "Categories", ("UserId", AdminId), ("Name", "Lebensmittel"), ("Icon", "cart"), ("Color", "#00aa00"), ("IsDefault", false));

        var checking = await Insert(c, "Accounts", ("UserId", AdminId), ("Name", "Girokonto"), ("Type", 0), ("Color", "#3366ff"), ("IsDefault", true), ("CurrentBalance", 100m));
        await Insert(c, "Accounts", ("UserId", AdminId), ("Name", "Tagesgeld"), ("Type", 1), ("Color", "#33cc66"), ("IsDefault", false), ("CurrentBalance", 2500m));
        await Insert(c, "Accounts", ("UserId", member), ("Name", "Konto von second"), ("Type", 0), ("Color", "#999999"), ("IsDefault", true), ("CurrentBalance", 0m));

        for (var i = 1; i <= 3; i++)
            await Insert(c, "Transactions", ("UserId", AdminId), ("AccountId", checking), ("Amount", 10m * i), ("Description", "Buchung " + i),
                ("Date", Now.Date.AddDays(-i)), ("CategoryId", i == 1 ? category : null), ("Type", 1), ("Notes", ""),
                ("IsBankSynced", true), ("IsPending", false));

        // A shared account (owner Anna, member second) with two transactions: v2026.0.38 had them, this build turned them
        // into a normal account of the owner (RemoveSharedAccounts).
        var shared = await Insert(c, "SharedAccounts", ("OwnerId", AdminId), ("Name", "Haushalt"), ("Color", "#ff9900"), ("CurrentBalance", 321m), ("CreatedAt", Now));
        await InsertLink(c, "SharedAccountMembers", ("SharedAccountId", shared), ("UserId", AdminId), ("JoinedAt", Now));
        await InsertLink(c, "SharedAccountMembers", ("SharedAccountId", shared), ("UserId", member), ("JoinedAt", Now));
        await Insert(c, "SharedAccountTransactions", ("SharedAccountId", shared), ("Amount", 55m), ("Description", "Miete Anteil"), ("Date", Now.Date),
            ("CategoryId", category), ("Type", 1), ("Notes", "n"), ("IsBankSynced", true), ("IsPending", false), ("CreatedAt", Now));
        await Insert(c, "SharedAccountTransactions", ("SharedAccountId", shared), ("Amount", 12m), ("Description", "Strom"), ("Date", Now.Date),
            ("CategoryId", null), ("Type", 1), ("Notes", null), ("IsBankSynced", true), ("IsPending", true), ("CreatedAt", Now));

        // Bank connections as that release stored them: one account per connection, the login and PIN in CBC.
        await Insert(c, "BankConnections", ("UserId", AdminId), ("BankName", "Testbank"), ("BlzCode", 12345678), ("FinTsUrl", "https://bank.example.net/fints"),
            ("EncryptedUsername", LegacyCbc(BankLoginA)), ("EncryptedPin", LegacyCbc(BankPinA)), ("CreatedAt", Now),
            ("AccountId", checking), ("Iban", "DE02120300000000202051"), ("Bic", "BYLADEM1001"), ("IsActive", true), ("SyncStatus", 0), ("LastImportedCount", 3), ("LastBankBalance", 90m));
        await Insert(c, "BankConnections", ("UserId", AdminId), ("BankName", "Gemeinschaftsbank"), ("BlzCode", 87654321), ("FinTsUrl", "https://shared.example.net/fints"),
            ("EncryptedUsername", LegacyCbc(BankLoginShared)), ("EncryptedPin", LegacyCbc(BankPinShared)), ("CreatedAt", Now),
            ("SharedAccountId", shared), ("Iban", "DE89370400440532013000"), ("IsActive", true), ("SyncStatus", 0), ("LastImportedCount", 0));

        // The browser's session: the refresh token as that release stored it (SHA-256 as base64 of the raw value).
        await Insert(c, "RefreshTokens", ("UserId", AdminId), ("TokenHash", Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(RawRefreshToken)))),
            ("CreatedAt", Now), ("ExpiresAt", Now.AddDays(20)), ("CreatedByIp", "198.51.100.7"));
    }

    // Inserts one row (parameters, no string building of values) and returns its generated id.
    private static async Task<int> Insert(NpgsqlConnection conn, string table, params (string Column, object? Value)[] values) =>
        Convert.ToInt32(await Run(conn, table, values, " RETURNING \"Id\""));

    // Link tables have a composite key and no id.
    private static Task InsertLink(NpgsqlConnection conn, string table, params (string Column, object? Value)[] values) =>
        Run(conn, table, values, "");

    private static async Task<object?> Run(NpgsqlConnection conn, string table, (string Column, object? Value)[] values, string returning)
    {
        var columns = string.Join(", ", values.Select(v => $"\"{v.Column}\""));
        var names = string.Join(", ", values.Select((_, i) => $"@p{i}"));
        await using var cmd = new NpgsqlCommand($"INSERT INTO \"{table}\" ({columns}) VALUES ({names}){returning}", conn);
        for (var i = 0; i < values.Length; i++)
            cmd.Parameters.AddWithValue($"p{i}", values[i].Value ?? DBNull.Value);
        return await cmd.ExecuteScalarAsync();
    }
}

// In the CI job postgres-import (filter Category=PostgresImport) against PostgreSQL 17 and 19.
[Trait("Category", "PostgresImport")]
public class UpgradeFromV2026038Tests(V2026038App app) : IClassFixture<V2026038App>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Totp(string base32) => new Totp(Base32Encoding.ToBytes(base32)).ComputeTotp(DateTime.UtcNow);

    private ImportRecord? Record()
    {
        using var connection = new SqliteConnection(SqliteConnections.Maintenance(app.DatabaseFile, SqliteOpenMode.ReadWrite));
        connection.Open();
        return ImportRecord.ReadAsync(connection, Ct).GetAwaiter().GetResult().Record;
    }

    [Fact]
    public async Task PostgreSQL_gets_every_newer_migration_first_and_the_new_file_starts_at_InitialCreate()
    {
        PgTest.Require();
        var postgres = V2026038App.PostgresMigrations().ToList();
        var newer = postgres.Count - postgres.IndexOf(V2026038App.LastMigrationOfThatRelease) - 1;
        Assert.True(newer > 0, "this build has PostgreSQL migrations newer than v2026.0.38");

        // PostgreSQL: the open migrations ran there (before the copy), each exactly once.
        Assert.Equal((long)postgres.Count, await app.PostgresScalarAsync("SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Equal(postgres.Last(), await app.PostgresScalarAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\" DESC LIMIT 1"));

        // SQLite: exactly InitialCreate, nothing pending.
        Assert.Equal(1L, await app.ScalarAsync("SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Equal(ImportSchema.InitialCreateMigrationId, await app.ScalarAsync("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\""));
        await using var db = app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));

        // The record and the marker say where the data came from.
        var record = Record();
        Assert.NotNull(record);
        Assert.Equal(newer, record.PostgresMigrationsRun);
        Assert.Equal(postgres.Last(), record.PostgresLastMigration);
        Assert.Equal(ImportSchema.Tables.Count, record.Tables.Count);
        Assert.Equal(DatabaseMarker.KindImport, DatabaseMarker.Read(Path.Combine(app.DataPath, DatabaseLocation.MarkerFileName))?.Kind);
    }

    [Fact]
    public async Task Users_accounts_and_transactions_survive_and_the_shared_account_became_a_normal_one()
    {
        PgTest.Require();
        Assert.Equal(3L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Users\""));
        // "Anna" and "anna" differ only in case: both stay, the later one gets the numbered normalised name.
        Assert.Equal("ANNA", await app.ScalarAsync("SELECT \"NormalizedUsername\" FROM \"Users\" WHERE \"Username\" = 'Anna'"));
        Assert.StartsWith("ANNA#", (string)(await app.ScalarAsync("SELECT \"NormalizedUsername\" FROM \"Users\" WHERE \"Username\" = 'anna'"))!);

        // 3 personal accounts + the shared account that now belongs to its owner.
        Assert.Equal(4L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Accounts\""));
        Assert.Equal(3L, await app.ScalarAsync($"SELECT COUNT(*) FROM \"Accounts\" WHERE \"UserId\" = {app.AdminId}"));
        // Amounts are stored as text in SQLite; the value counts, not its spelling.
        var balance = (string)(await app.ScalarAsync($"SELECT \"CurrentBalance\" FROM \"Accounts\" WHERE \"UserId\" = {app.AdminId} AND \"Name\" = 'Haushalt'"))!;
        Assert.Equal(321m, decimal.Parse(balance, System.Globalization.CultureInfo.InvariantCulture));

        // 3 own transactions + the 2 of the shared account.
        Assert.Equal(5L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Transactions\""));
        Assert.Equal(2L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Transactions\" t JOIN \"Accounts\" a ON a.\"Id\" = t.\"AccountId\" WHERE a.\"Name\" = 'Haushalt'"));
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM sqlite_master WHERE name IN ('SharedAccounts', 'SharedAccountMembers', 'SharedAccountTransactions')"));
    }

    [Fact]
    public async Task Every_account_of_the_old_release_counts_as_seeded_so_no_default_list_is_refilled()
    {
        PgTest.Require();
        // The migration marks the accounts that existed before the marker column: the old start-up seeding
        // had already been through them, so "deleted stays deleted" applies from the first start on.
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Users\" WHERE \"DefaultListsSeededAt\" IS NULL"));
        // And the start-up seeding gave nobody defaults on top (the old state had no payment methods or lenders).
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM \"PaymentMethods\""));
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM \"Lenders\""));
    }

    [Fact]
    public async Task Both_bank_connections_survive_with_their_account_and_their_credentials_are_re_encrypted_and_still_readable()
    {
        PgTest.Require();
        Assert.Equal(2L, await app.ScalarAsync("SELECT COUNT(*) FROM \"BankConnections\""));
        Assert.Equal(2L, await app.ScalarAsync("SELECT COUNT(*) FROM \"BankConnectionAccounts\""));
        // The connection of the shared account now points at the owner's new account.
        Assert.Equal(1L, await app.ScalarAsync(
            "SELECT COUNT(*) FROM \"BankConnectionAccounts\" b JOIN \"Accounts\" a ON a.\"Id\" = b.\"AccountId\" WHERE a.\"Name\" = 'Haushalt' AND b.\"Iban\" = 'DE89370400440532013000'"));
        Assert.Equal(1L, await app.ScalarAsync(
            "SELECT COUNT(*) FROM \"BankConnectionAccounts\" b JOIN \"Accounts\" a ON a.\"Id\" = b.\"AccountId\" WHERE a.\"Name\" = 'Girokonto' AND b.\"Iban\" = 'DE02120300000000202051'"));

        // Nothing is left in the old CBC format, and the key of the old installation reads every value.
        Assert.Equal(0L, await app.ScalarAsync("SELECT COUNT(*) FROM \"BankConnections\" WHERE \"EncryptedUsername\" NOT LIKE 'v1:%' OR \"EncryptedPin\" NOT LIKE 'v1:%'"));
        var encryption = app.Services.GetRequiredService<EncryptionService>();
        var logins = new List<string>();
        var pins = new List<string>();
        await using var db = app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();
        foreach (var bc in await db.BankConnections.ToListAsync(Ct))
        {
            logins.Add(encryption.Decrypt(bc.EncryptedUsername));
            pins.Add(encryption.Decrypt(bc.EncryptedPin));
        }
        Assert.Equivalent(new[] { V2026038App.BankLoginA, V2026038App.BankLoginShared }, logins);
        Assert.Equivalent(new[] { V2026038App.BankPinA, V2026038App.BankPinShared }, pins);

        var totp = (string)(await app.ScalarAsync($"SELECT \"TwoFactorSecret\" FROM \"Users\" WHERE \"Username\" = '{V2026038App.Member}'"))!;
        Assert.StartsWith("v1:", totp);
        Assert.Equal(V2026038App.TotpSecret, encryption.Decrypt(totp));
    }

    [Fact]
    public async Task The_old_users_sign_in_with_their_old_passwords_and_the_two_names_that_differ_in_case_stay_apart()
    {
        PgTest.Require();
        foreach (var name in new[] { V2026038App.AdminName, V2026038App.SameNameOtherCase })
        {
            using var client = app.Client();
            var response = await client.PostAsJsonAsync("/api/auth/login", new { username = name, password = V2026038App.Password }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(name, (await response.JsonAsync()).GetProperty("username").GetString());
        }
    }

    [Fact]
    public async Task The_moved_TOTP_secret_still_signs_in_with_a_code()
    {
        PgTest.Require();
        using var client = app.Client();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = V2026038App.Member, password = V2026038App.Password }, Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.JsonAsync();
        Assert.True(body.GetProperty("twoFactorRequired").GetBoolean());

        var verify = await client.PostAsJsonAsync("/api/auth/login/verify-2fa",
            new { twoFactorToken = body.GetProperty("twoFactorToken").GetString(), code = Totp(V2026038App.TotpSecret) }, Ct);

        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.False(string.IsNullOrEmpty((await verify.JsonAsync()).GetProperty("token").GetString()));
    }

    [Fact]
    public async Task The_browser_session_of_the_old_release_keeps_working_through_the_old_cookie_name()
    {
        PgTest.Require();
        using var client = app.Client();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", LegacyNames.LegacyRefreshCookieName + "=" + V2026038App.RawRefreshToken);

        var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await response.JsonAsync()).GetProperty("token").GetString();
        Assert.False(string.IsNullOrEmpty(token));
        Assert.NotNull(ApiHelpers.CookieValue(response, "klarix_refresh"));
        // The access token of that session is a working one.
        using var signedIn = app.Client(bearer: token);
        Assert.Equal(HttpStatusCode.OK, (await signedIn.GetAsync("/api/auth/me", Ct)).StatusCode);
    }
}
