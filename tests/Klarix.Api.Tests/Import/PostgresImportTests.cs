using System.Collections;
using Klarix.Api.Data;
using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Klarix.Api.Tests.Import;

// The move against a real PostgreSQL server (CI job postgres-import, PostgreSQL 17 and 19; locally with KLARIX_TEST_PG): the
// driver reads every kind as the app wrote it, the snapshot, the sequences, the PostgreSQL migrations, the error causes, and
// that PostgreSQL is never changed beyond its own pending migrations.
[Trait("Category", "PostgresImport")]
public class PostgresImportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ImportHarness Harness(string dataRoot, PgDatabase database, IDictionary<string, string?>? extra = null, ImportHooks? hooks = null)
    {
        var settings = database.DbSettings();
        foreach (var (k, v) in extra ?? new Dictionary<string, string?>()) settings[k] = v;
        return new ImportHarness(dataRoot, new PostgresSourceFactory(), settings, hooks);
    }

    // Fills a migrated PostgreSQL database with every kind of value and its edges, the way the app's EF Core model stored them.
    private static async Task FillAsync(PgDatabase database)
    {
        var created = new DateTime(2026, 11, 30, 18, 45, 1, DateTimeKind.Unspecified).AddTicks(987650);
        await using var c = await database.OpenAsync();
        async Task Run(string sql, params (string Name, object? Value, NpgsqlDbType? Type)[] values)
        {
            await using var command = new NpgsqlCommand(sql, c);
            foreach (var (name, value, type) in values)
            {
                var p = type is { } t ? new NpgsqlParameter(name, t) : new NpgsqlParameter { ParameterName = name };
                p.Value = value ?? DBNull.Value;
                command.Parameters.Add(p);
            }
            await command.ExecuteNonQueryAsync(Ct);
        }

        await Run("""
            INSERT INTO "Users" ("Username","NormalizedUsername","PasswordHash","DisplayName","Email","Role","PlayDashboardAnimations","DashboardLayoutJson",
              "IconPack","CreatedAt","MustChangePassword","SessionVersion","CountdownEnabled","CountdownItemsJson","TwoFactorEnabled","TwoFactorLastTimeStep",
              "WebAuthnUserHandle","MlModelTrainedTxCount")
            VALUES ('anna','ANNA','$2a$11$invented','Anna Ä 🐷','','Administrator',true,@layout,'material',@created,false,3,false,@countdown,false,@step,@handle,17)
            """,
            ("layout", "{\"order\": [1, 2], \"ä\": \"ö\"}", NpgsqlDbType.Jsonb), ("countdown", "[]", NpgsqlDbType.Jsonb), ("created", created, NpgsqlDbType.Timestamp),
            ("step", long.MinValue, null), ("handle", new byte[] { 0, 1, 2, 250 }, null));
        await Run("""
            INSERT INTO "Users" ("Username","NormalizedUsername","PasswordHash","DisplayName","Email","Role","PlayDashboardAnimations","IconPack","CreatedAt",
              "MustChangePassword","SessionVersion","CountdownEnabled","TwoFactorEnabled","TwoFactorSecret","MlModelTrainedTxCount")
            VALUES ('bert','BERT','$2a$11$invented','','bert@example.org','Benutzer',false,'material',@created,true,0,false,true,'v1:invented',0)
            """, ("created", created.AddDays(1), NpgsqlDbType.Timestamp));
        await Run("""INSERT INTO "Accounts" ("UserId","Name","Type","Color","IsDefault","CurrentBalance") VALUES (1,'Giro',0,'#3366ff',true,123.456789012345678), (2,'Tages',1,'#33cc66',false,0.00), (1,'gelöscht',0,'#000',false,1)""");
        await Run("""DELETE FROM "Accounts" WHERE "Name" = 'gelöscht'""");
        await Run("""INSERT INTO "Categories" ("UserId","Name","Color","Icon","IsDefault") VALUES (1,'Lebensmittel','#00aa00','cart',false)""");
        await Run("""INSERT INTO "Categories" ("UserId","Name","Color","Icon","IsDefault","ParentCategoryId") VALUES (1,'Obst','#00aa00','apple',false,1)""");
        await Run("""INSERT INTO "Lenders" ("UserId","Name","Icon","Color") VALUES (1,'Bank','bank','#000')""");
        await Run("""
            INSERT INTO "Debts" ("UserId","Name","OriginalAmount","RemainingAmount","InterestRate","IntroInterestRate","IntroMonths","MonthlyPayment","StartDate",
              "AccountId","LenderId","Color","CreatedAt")
            VALUES (1,'Kredit',5000,4321.09,1.235,0.000,6,99.90,@start,1,1,'#f00',@created)
            """, ("start", new DateOnly(2026, 2, 28), NpgsqlDbType.Date), ("created", created, NpgsqlDbType.Timestamp));
        await Run("""
            INSERT INTO "Transactions" ("UserId","Amount","Description","Date","CategoryId","Type","Notes","AccountId","DebtId","IsBankSynced","IsPending","EndToEndReference")
            VALUES (1,12.50,'Wochenmarkt Äpfel',@d,2,1,'',1,1,true,false,'E2E-1'), (2,-0.01,'Rundung',@d0,NULL,0,'zwei' || chr(10) || 'Zeilen',2,NULL,false,true,NULL)
            """, ("d", created, NpgsqlDbType.Timestamp), ("d0", created.Date, NpgsqlDbType.Timestamp));
        await Run("""
            INSERT INTO "WebAuthnCredentials" ("UserId","CredentialId","PublicKey","SignCount","Name","IsDiscoverable","AaGuid","CreatedAt")
            VALUES (1,@cred,@key,4294967295,'Schlüssel',true,@guid,@created)
            """, ("cred", new byte[] { 9, 8, 7 }, null), ("key", Enumerable.Range(0, 300).Select(i => (byte)i).ToArray(), null),
            ("guid", Guid.Parse("8a1c3e5f-0b2d-4c6e-9f7a-abcdefabcdef"), null), ("created", created, NpgsqlDbType.Timestamp));
        await Run("""
            INSERT INTO "BankConnections" ("UserId","BankName","BlzCode","FinTsUrl","EncryptedUsername","EncryptedPin","CreatedAt")
            VALUES (1,'Testbank',12345678,'https://bank.example.net/fints','v1:invented','aW52ZW50ZWQtY2Jj',@created)
            """, ("created", created, NpgsqlDbType.Timestamp));
        await Run("""
            INSERT INTO "BankConnectionAccounts" ("BankConnectionId","AccountId","BankAccountNumber","SyncStatus","LastBankBalance","LastImportedCount","IsActive","CreatedAt")
            VALUES (1,1,'000123',0,99.123456,3,true,@created)
            """, ("created", created, NpgsqlDbType.Timestamp));
        await Run("""INSERT INTO "SystemSettings" ("Key","Value") VALUES ('feature.goals','true'), ('Änderung',''), ('B','x')""");
    }

    [Fact]
    public async Task Every_table_reads_the_same_through_EF_Core_on_both_sides_and_ids_are_never_handed_out_twice()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        await using (var db = database.Context()) await db.Database.MigrateAsync(Ct);
        await FillAsync(database);
        var before = await TableCountsAsync(database);

        using var dir = new TempDir();
        using (var harness = Harness(dir.Path, database))
        {
            Assert.True(await harness.StartAsync(), harness.AllText);
            Assert.DoesNotContain(harness.Log.All, l => l.Contains(database.Settings.Password, StringComparison.Ordinal) && database.Settings.Password.Length > 3);

            await using var pg = database.Context();
            await using var sqlite = harness.Context();
            foreach (var entityType in pg.Model.GetEntityTypes())
            {
                var expected = await RowsAsync(pg, entityType.ClrType);
                var actual = await RowsAsync(sqlite, entityType.ClrType);
                if (entityType.ClrType == typeof(Klarix.Api.Data.Models.SystemSetting))
                    actual = actual.Where(r => (string)r[0]! != ImportRecord.Key).ToList();
                if (entityType.ClrType == typeof(Klarix.Api.Data.Models.ActivityLog))
                    actual = actual.Where(r => (string)r[Array.IndexOf(Columns(sqlite, entityType.ClrType), "Action")]! != "DatabaseImported").ToList();
                Assert.True(expected.Count == actual.Count, $"{entityType.ClrType.Name}: {expected.Count} rows in PostgreSQL, {actual.Count} in SQLite");
                for (var i = 0; i < expected.Count; i++)
                    for (var c = 0; c < expected[i].Length; c++)
                        Assert.True(Same(expected[i][c], actual[i][c]),
                            $"{entityType.ClrType.Name} row {i} {Columns(pg, entityType.ClrType)[c]}: {expected[i][c]} != {actual[i][c]}");
            }

            // The account with id 3 was deleted in PostgreSQL; its id stays used.
            sqlite.Accounts.Add(new Klarix.Api.Data.Models.Account { UserId = 1, Name = "neu" });
            await sqlite.SaveChangesAsync(Ct);
            Assert.Equal(4, (await sqlite.Accounts.SingleAsync(a => a.Name == "neu", Ct)).Id);
        }

        // PostgreSQL itself is unchanged.
        Assert.Equal(before, await TableCountsAsync(database));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Pending_PostgreSQL_migrations_run_first_and_a_failure_after_them_is_named()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        var all = database.Context().Database.GetMigrations().ToList();
        await using (var db = database.Context()) await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(all[^3], Ct);

        using var dir = new TempDir();
        var hooks = new ImportHooks { AfterStep = (s, _) => s == ImportStep.FileCreated ? throw new InvalidOperationException("simulated failure") : Task.CompletedTask };
        using (var failing = Harness(dir.Path, database, hooks: hooks))
        {
            Assert.False(await failing.StartAsync());
            Assert.Contains(failing.Info, l => l == "PostgreSQL-Datenbank wird auf den letzten Stand gebracht: 2 Migration(en) offen.");
            Assert.Contains("die PostgreSQL-Datenbank ist unverändert, bis auf 2 ausgeführte Migration(en).", Assert.Single(failing.Critical));
        }
        Assert.Equal((long)all.Count, await database.ScalarAsync("SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));

        using var next = Harness(dir.Path, database);
        Assert.True(await next.StartAsync(), next.AllText);
        Assert.Contains(next.Info, l => l == $"PostgreSQL-Datenbank ist auf dem letzten Stand ({all[^1]}).");
        Assert.Equal(0, next.Record()!.PostgresMigrationsRun);
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task A_missing_database_is_named_and_never_created()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync(create: false);
        using var dir = new TempDir();
        using var harness = Harness(dir.Path, database);

        Assert.False(await harness.StartAsync());
        Assert.Contains($"fehlgeschlagen: die Datenbank {database.Name} gibt es auf diesem Server nicht; DB_NAME prüfen.", Assert.Single(harness.Critical));
        Assert.False(await database.ExistsAsync());
        Assert.False(File.Exists(harness.File));
    }

    [Fact]
    public async Task An_empty_database_gives_a_new_SQLite_database_and_stays_empty()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        using var dir = new TempDir();
        using var harness = Harness(dir.Path, database);

        Assert.True(await harness.StartAsync(), harness.AllText);
        Assert.Contains(harness.Info, l => l.Contains("enthält keine Klarix-Daten. Klarix legt eine neue Datenbank in"));
        Assert.Equal(0L, await database.ScalarAsync("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public'"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task A_wrong_password_is_named_without_the_password()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        var wrong = TestSecrets.WrongPassword();
        using var dir = new TempDir();
        using var harness = Harness(dir.Path, database, new Dictionary<string, string?> { ["DB_PASSWORD"] = wrong });

        Assert.False(await harness.StartAsync());
        Assert.Contains($"fehlgeschlagen: Anmeldung als {database.Settings.User} abgelehnt; DB_USER und DB_PASSWORD prüfen.", Assert.Single(harness.Critical));
        Assert.DoesNotContain(harness.Log.All, l => l.Contains(wrong, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_changed_copy_is_caught_and_PostgreSQL_stays_as_it_was()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        await using (var db = database.Context()) await db.Database.MigrateAsync(Ct);
        await FillAsync(database);

        using var dir = new TempDir();
        var hooks = new ImportHooks
        {
            AfterStep = (s, path) =>
            {
                if (s == ImportStep.Copied) DatabaseHarness.Sql(path, "UPDATE \"Transactions\" SET \"Amount\" = '12.51' WHERE \"Id\" = 1");
                return Task.CompletedTask;
            },
        };
        using var harness = Harness(dir.Path, database, hooks: hooks);
        Assert.False(await harness.StartAsync());
        Assert.Contains("fehlgeschlagen: Tabelle Transactions: der Inhalt weicht ab (Prüfsumme PostgreSQL ", Assert.Single(harness.Critical));
        Assert.Equal(12.50m, (decimal)(await database.ScalarAsync("SELECT \"Amount\" FROM \"Transactions\" WHERE \"Id\" = 1"))!);
        Assert.False(File.Exists(harness.File));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task The_comparison_at_start_follows_PostgreSQL_unchanged_changed_and_unused_changed_and_used()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        await using (var db = database.Context()) await db.Database.MigrateAsync(Ct);
        await FillAsync(database);
        using var dir = new TempDir();

        using (var first = Harness(dir.Path, database)) Assert.True(await first.StartAsync(), first.AllText);

        using (var unchanged = Harness(dir.Path, database))
        {
            Assert.True(await unchanged.StartAsync(), unchanged.AllText);
            Assert.Contains(unchanged.Info, l => l.Contains("ist seit der Übernahme am") && l.EndsWith("unverändert. Die DB_*-Angaben werden nicht mehr gebraucht.", StringComparison.Ordinal));
        }

        // An old version wrote to PostgreSQL, nobody used klarix.db yet: moved again automatically.
        await database.ExecuteAsync("UPDATE \"Accounts\" SET \"Name\" = 'geändert' WHERE \"Id\" = 1");
        using (var automatic = Harness(dir.Path, database))
        {
            Assert.True(await automatic.StartAsync(), automatic.AllText);
            Assert.Contains(automatic.Info, l => l.StartsWith("PostgreSQL wurde nach der Übernahme geändert, die bisherige klarix.db wurde aber nie benutzt", StringComparison.Ordinal));
            Assert.Equal("geändert", DatabaseHarness.Sql(automatic.File, "SELECT \"Name\" FROM \"Accounts\" WHERE \"Id\" = 1"));
            await automatic.FirstStartCompletedAsync();
        }

        // Now the file was used: a further change stops the start; the reimport variable takes PostgreSQL's data once.
        await database.ExecuteAsync("DELETE FROM \"Transactions\" WHERE \"Id\" = 2");
        using (var refused = Harness(dir.Path, database))
        {
            Assert.False(await refused.StartAsync());
            Assert.Contains("noch geändert (Transactions: 2 → 1 Zeile).", Assert.Single(refused.Critical));
        }
        var token = new Dictionary<string, string?> { [DatabaseStartup.ReimportVariable] = "2026-12-04" };
        using (var reimport = Harness(dir.Path, database, token))
        {
            Assert.True(await reimport.StartAsync(), reimport.AllText);
            Assert.Equal(1L, DatabaseHarness.Sql(reimport.File, "SELECT COUNT(*) FROM \"Transactions\""));
        }
        using (var again = Harness(dir.Path, database, token))
        {
            Assert.True(await again.StartAsync(), again.AllText);
            Assert.DoesNotContain(again.Info, l => l.StartsWith("KLARIX_POSTGRES_REIMPORT=", StringComparison.Ordinal));
        }
        Assert.Equal(2, Directory.EnumerateFiles(dir.Path, "klarix.db.replaced-*").Count(f => !f.EndsWith("-wal") && !f.EndsWith("-shm")));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task The_probe_never_changes_PostgreSQL()
    {
        PgTest.Require();
        await using var database = await PgDatabase.CreateAsync();
        var all = database.Context().Database.GetMigrations().ToList();
        await using (var db = database.Context()) await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(all[^2], Ct);
        using var dir = new TempDir();

        Assert.Equal(2, await ProbeAsync(dir.Path, database));
        Assert.Equal((long)all.Count - 1, await database.ScalarAsync("SELECT COUNT(*) FROM \"__EFMigrationsHistory\""));
        Assert.Empty(Directory.EnumerateFiles(dir.Path, "*.db"));

        await using (var db = database.Context()) await db.Database.MigrateAsync(Ct);
        await FillAsync(database);
        var before = await TableCountsAsync(database);
        Assert.Equal(0, await ProbeAsync(dir.Path, database));
        Assert.Equal(before, await TableCountsAsync(database));
        Assert.Single(Directory.EnumerateFiles(dir.Path, "klarix-probe-*.db"));
        Assert.False(File.Exists(Path.Combine(dir.Path, DatabaseLocation.FileName)));
        SqliteConnection.ClearAllPools();
    }

    private static async Task<int> ProbeAsync(string dataRoot, PgDatabase database)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(database.DbSettings()).Build();
        return await PostgresImportRegistration.RunImportCommandAsync(["--probe"], new DatabaseLocation(dataRoot), configuration,
            services => services.AddLogging(b => b.AddProvider(new ListLoggerProvider())), Ct);
    }

    // Row counts of every public table (and the migration history), to show PostgreSQL was not written to.
    private static async Task<string> TableCountsAsync(PgDatabase database)
    {
        await using var c = await database.OpenAsync();
        var tables = new List<string>();
        await using (var command = new NpgsqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' ORDER BY table_name", c))
        await using (var reader = await command.ExecuteReaderAsync(Ct))
            while (await reader.ReadAsync(Ct)) tables.Add(reader.GetString(0));
        var counts = new List<string>();
        foreach (var t in tables)
        {
            await using var command = new NpgsqlCommand($"SELECT COUNT(*) FROM \"{t}\"", c);
            counts.Add($"{t}={await command.ExecuteScalarAsync(Ct)}");
        }
        return string.Join(", ", counts);
    }

    private static string[] Columns(DbContext db, Type type) =>
        db.Model.FindEntityType(type)!.GetProperties().Select(p => p.Name).ToArray();

    // All rows of an entity, scalar properties in model order, ordered by primary key.
    private static async Task<List<object?[]>> RowsAsync(DbContext db, Type type)
    {
        var entity = db.Model.FindEntityType(type)!;
        var properties = entity.GetProperties().ToList();
        var key = entity.FindPrimaryKey()!.Properties.Single();
        var set = (IQueryable)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(type).Invoke(db, null)!;
        var rows = new List<object?[]>();
        foreach (var item in await Task.Run(() => set.Cast<object>().AsNoTracking().ToList(), Ct))
            rows.Add(properties.Select(p => p.PropertyInfo?.GetValue(item)).ToArray());
        var keyIndex = properties.IndexOf(key);
        return rows.OrderBy(r => r[keyIndex] is string s ? s : Convert.ToInt64(r[keyIndex]).ToString("D20"), StringComparer.Ordinal).ToList();
    }

    private static bool Same(object? a, object? b) => (a, b) switch
    {
        (null, null) => true,
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        (DateTime x, DateTime y) => x.Ticks == y.Ticks,
        (IEnumerable, _) when a is not string => true,   // navigation collections are not loaded
        _ => Equals(a, b),
    };
}
