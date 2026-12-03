using System.Text.Json;
using Klarix.Api.Data.Models;
using Klarix.Api.Data.Postgres;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Services;
using Klarix.Api.Tests.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Import;

// The whole move as the start runs it (rows R1, R2, R4, R5, R9 of the start decisions), with the
// real importer, the real SQLite side and a fake PostgreSQL. What only PostgreSQL can show (the driver, the snapshot, the
// sequences, the migrations) is in PostgresImportTests.
public class ImportFlowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string StartRefusal = "Start abgebrochen: Die Übernahme aus PostgreSQL (pg.example.net:5432/klarix) ist fehlgeschlagen: ";

    // A small installation with every kind of value and its edges, consistent along all foreign keys. Ids have gaps (rows that
    // were deleted) and the sequences are ahead of the highest id.
    public static FakeSource Sample()
    {
        var s = new FakeSource();
        var created = new DateTime(2026, 11, 30, 18, 45, 1, DateTimeKind.Unspecified).AddTicks(987650);
        s.Add("Users", ("Id", 1), ("Username", "anna"), ("NormalizedUsername", "ANNA"), ("PasswordHash", "$2a$11$invented.hash.for.tests.only"),
            ("DisplayName", "Anna Ä 🐷"), ("Role", "Administrator"), ("PlayDashboardAnimations", true), ("DashboardLayoutJson", "{\"order\": [1, 2]}"),
            ("IconPack", "material"), ("CreatedAt", created), ("SessionVersion", 3), ("TwoFactorLastTimeStep", long.MinValue),
            ("WebAuthnUserHandle", new byte[] { 0, 1, 2, 250 }), ("MlModelTrainedTxCount", 17));
        s.Add("Users", ("Id", 3), ("Username", "bert"), ("NormalizedUsername", "BERT"), ("DisplayName", ""), ("Email", "bert@example.org"),
            ("Role", "Benutzer"), ("CreatedAt", created.AddDays(1)), ("TwoFactorEnabled", true), ("TwoFactorSecret", "v1:invented-ciphertext"),
            ("LastLoginAt", created.AddDays(2)));
        s.Add("Accounts", ("Id", 1), ("UserId", 1), ("Name", "Girokonto"), ("Type", 0), ("Color", "#3366ff"), ("IsDefault", true), ("CurrentBalance", 123.456789012345678m));
        s.Add("Accounts", ("Id", 2), ("UserId", 3), ("Name", "Tagesgeld"), ("Type", 1), ("Color", "#33cc66"), ("CurrentBalance", 0.00m));
        s.Add("Categories", ("Id", 1), ("UserId", 1), ("Name", "Lebensmittel"), ("Color", "#00aa00"), ("Icon", "cart"));
        s.Add("Categories", ("Id", 2), ("UserId", 1), ("Name", "Obst"), ("Color", "#00aa00"), ("Icon", "apple"), ("ParentCategoryId", 1));
        s.Add("Lenders", ("Id", 1), ("UserId", 1), ("Name", "Bank"), ("Icon", "bank"), ("Color", "#000000"));
        s.Add("PaymentMethods", ("Id", 4), ("UserId", 1), ("Name", "Karte"), ("Icon", "card"), ("Color", "#111111"));
        s.Add("Debts", ("Id", 1), ("UserId", 1), ("Name", "Kredit"), ("OriginalAmount", 5000.00m), ("RemainingAmount", 4321.09m), ("InterestRate", 1.235m),
            ("IntroInterestRate", 0.000m), ("IntroMonths", 6), ("MonthlyPayment", 99.90m), ("StartDate", new DateOnly(2026, 2, 28)), ("AccountId", 1),
            ("LenderId", 1), ("Color", "#ff0000"), ("CreatedAt", created));
        s.Add("Transactions", ("Id", 1), ("UserId", 1), ("Amount", 12.50m), ("Description", "Wochenmarkt Äpfel"), ("Date", created), ("CategoryId", 2),
            ("Type", 1), ("Notes", ""), ("AccountId", 1), ("DebtId", 1), ("IsBankSynced", true), ("EndToEndReference", "E2E-1"));
        s.Add("Transactions", ("Id", 7), ("UserId", 3), ("Amount", -0.01m), ("Description", "Rundung"), ("Date", created.Date), ("Type", 0),
            ("Notes", "zwei\nZeilen"), ("AccountId", 2), ("IsPending", true));
        s.Add("RecurringTransactions", ("Id", 1), ("UserId", 1), ("Description", "Miete"), ("Amount", 800.00m), ("Type", "expense"), ("AccountId", 1),
            ("DayOfMonth", 1), ("IsActive", true), ("CreatedAt", created), ("SourceTransactionId", 1));
        s.Add("Goals", ("Id", 1), ("UserId", 1), ("Name", "Urlaub"), ("TargetAmount", 2000.00m), ("CurrentAmount", 150.50m), ("Color", "#abcdef"),
            ("Icon", "sun"), ("Notes", ""), ("AccountId", 1), ("CreatedAt", created));
        s.Add("Budgets", ("Id", 1), ("UserId", 1), ("CategoryId", 1), ("PlannedAmount", 300.00m), ("Month", 12), ("Year", 2026));
        s.Add("CategoryRules", ("Id", 1), ("UserId", 1), ("Pattern", "MARKT"), ("CategoryId", 1), ("MatchCount", 4), ("LastUsed", created));
        s.Add("BankConnections", ("Id", 1), ("UserId", 1), ("BankName", "Testbank"), ("BlzCode", 12345678), ("FinTsUrl", "https://bank.example.net/fints"),
            ("EncryptedUsername", "v1:invented-login"), ("EncryptedPin", "aW52ZW50ZWQtY2JjLXZhbHVl"), ("CreatedAt", created));
        s.Add("BankConnectionAccounts", ("Id", 1), ("BankConnectionId", 1), ("AccountId", 1), ("BankAccountNumber", "000123"), ("Iban", "DE02120300000000202051"),
            ("LastBankBalance", 99.123456m), ("LastImportedCount", 3), ("IsActive", true), ("CreatedAt", created), ("LastError", "Zeitüberschreitung"));
        s.Add("RefreshTokens", ("Id", 1), ("UserId", 1), ("TokenHash", "invented-hash"), ("ExpiresAt", created.AddDays(20)), ("CreatedAt", created),
            ("CreatedByIp", "198.51.100.7"), ("SessionVersion", 3));
        s.Add("Thresholds", ("Id", 1), ("UserId", 1), ("Metric", "cpu"), ("Warn", int.MinValue), ("Crit", int.MaxValue));
        s.Add("WebAuthnCredentials", ("Id", 1), ("UserId", 1), ("CredentialId", new byte[] { 9, 8, 7 }), ("PublicKey", new byte[] { 1, 2, 3, 4 }),
            ("SignCount", (long)uint.MaxValue), ("Name", "Schlüssel"), ("IsDiscoverable", true), ("AaGuid", Guid.Parse("8a1c3e5f-0b2d-4c6e-9f7a-abcdefabcdef")),
            ("CreatedAt", created));
        s.Add("DismissedRecurringSuggestions", ("Id", 1), ("UserId", 1), ("Pattern", "abo"), ("Amount", 9.99m), ("CreatedAt", created));
        s.Add("ActivityLogs", ("Id", 1), ("Username", "anna"), ("Action", "LoginSuccess"), ("Category", "Auth"), ("OccurredAt", created));
        s.Add("SystemSettings", ("Key", "feature.goals"), ("Value", "true"));
        s.Add("SystemSettings", ("Key", "Änderung"), ("Value", ""));
        s.Sequences["Users"] = 5;
        s.Sequences["Transactions"] = 10;
        s.Sequences["Accounts"] = 2;
        return s;
    }

    private static int SampleRows(FakeSource s) => s.Rows.Values.Sum(r => r.Count);

    private static void AssertNoPassword(ImportHarness harness) =>
        Assert.DoesNotContain(harness.Log.All, line => line.Contains(ImportHarness.Password, StringComparison.Ordinal));

    private static List<string> LooseFiles(string dataRoot) => Directory.EnumerateFiles(dataRoot)
        .Select(Path.GetFileName).Where(n => n!.Contains(".import.") || n.Contains(".replaced-")).Select(n => n!).Order().ToList();

    // ---------- the first start (R9) ----------

    [Fact]
    public async Task The_first_start_with_DB_HOST_moves_every_table_and_the_file_holds_exactly_the_values_of_PostgreSQL()
    {
        using var dir = new TempDir();
        var source = Sample();
        using var harness = new ImportHarness(dir.Path, source);

        Assert.True(await harness.StartAsync(), harness.AllText);

        // Every cell, read back through the decoder, equals what PostgreSQL handed over (decimal equality ignores the scale).
        await using (var connection = await ImportTargetFile.OpenAsync(harness.File, SqliteOpenMode.ReadOnly, Ct))
        {
            // The app adds its own rows to these two after the move (the import record, the activity-log entry).
            foreach (var table in ImportSchema.Tables.Where(t => t.Name is not ("SystemSettings" or "ActivityLogs")))
            {
                var expected = Ordered(source, table);
                await using var command = connection.CreateCommand();
                command.CommandText = ImportTargetFile.SelectAll(table);
                await using var reader = await command.ExecuteReaderAsync(Ct);
                var i = 0;
                while (await reader.ReadAsync(Ct))
                {
                    var row = table.Columns.Select((c, n) => ImportTargetFile.Decode(reader, n, c.Kind)).ToArray();
                    for (var c = 0; c < row.Length; c++)
                        Assert.True(Equals(Normalize(expected[i][c]), Normalize(row[c])), $"{table.Name} row {i} column {table.Columns[c].Name}: {expected[i][c]} != {row[c]}");
                    i++;
                }
                Assert.Equal(expected.Count, i);
            }
            Assert.Equal(["database.import", "feature.goals", "Änderung"],
                (await ImportTargetFile.FirstColumnAsync(connection, "SELECT \"Key\" FROM \"SystemSettings\"", Ct)).Order(StringComparer.Ordinal));
        }

        // The app reads the same values through EF Core.
        await using (var db = harness.Context())
        {
            var anna = await db.Users.SingleAsync(u => u.Id == 1, Ct);
            Assert.Equal("Anna Ä 🐷", anna.DisplayName);
            Assert.Equal(long.MinValue, anna.TwoFactorLastTimeStep);
            Assert.Equal(new byte[] { 0, 1, 2, 250 }, anna.WebAuthnUserHandle);
            Assert.Equal(new DateTime(2026, 11, 30, 18, 45, 1).AddTicks(987650), anna.CreatedAt);
            Assert.Equal(uint.MaxValue, (await db.WebAuthnCredentials.SingleAsync(Ct)).SignCount);
            Assert.Equal(Guid.Parse("8a1c3e5f-0b2d-4c6e-9f7a-abcdefabcdef"), (await db.WebAuthnCredentials.SingleAsync(Ct)).AaGuid);
            var debt = await db.Debts.SingleAsync(Ct);
            Assert.Equal(new DateOnly(2026, 2, 28), debt.StartDate);
            Assert.Equal(1.235m, debt.InterestRate);
            Assert.Equal(12.5m, (await db.Transactions.SingleAsync(t => t.Id == 1, Ct)).Amount);
            Assert.Equal(123.456789012345678m, (await db.Accounts.SingleAsync(a => a.Id == 1, Ct)).CurrentBalance);
            Assert.Equal(2, await db.Categories.CountAsync(c => c.ParentCategoryId != null || c.Id == 1, Ct));

            // sqlite_sequence follows PostgreSQL's sequences: deleted ids are never handed out again.
            db.Users.Add(new ApplicationUser { Username = "neu", NormalizedUsername = "NEU" });
            db.Transactions.Add(new Transaction { UserId = 1, Description = "neu", Amount = 1m });
            db.Accounts.Add(new Account { UserId = 1, Name = "neu" });
            await db.SaveChangesAsync(Ct);
            Assert.Equal(6, (await db.Users.SingleAsync(u => u.Username == "neu", Ct)).Id);
            Assert.Equal(11, (await db.Transactions.SingleAsync(t => t.Description == "neu", Ct)).Id);
            Assert.Equal(3, (await db.Accounts.SingleAsync(a => a.Name == "neu", Ct)).Id);
        }

        var marker = DatabaseMarker.Read(harness.Location.MarkerPath)!;
        Assert.Equal(DatabaseMarker.KindImport, marker.Kind);
        Assert.Equal("pg.example.net:5432/klarix", marker.ImportedFrom);

        var record = harness.Record()!;
        Assert.Equal(19, record.Tables.Count);
        Assert.Equal(SampleRows(source), record.TotalRows);
        Assert.Equal(new ImportRecordSource(FakeSource.Host, 5432, FakeSource.Database, FakeSource.User), record.Source);
        Assert.Equal(FakeSource.AllMigrations[^1], record.PostgresLastMigration);
        Assert.Equal(0, record.PostgresMigrationsRun);
        Assert.Null(record.ReimportToken);
        Assert.Null(record.FirstStartCompletedAt);
        Assert.True(record.ActivityLogged);
        Assert.Equal(ImportChecksum.Total(record.Tables.Select(t => new TableChecksum(t.Name, t.Rows, t.Sha256))), record.TotalSha256);

        Assert.Contains(harness.Info, l => l.StartsWith($"Übernahme aus PostgreSQL beginnt: Quelle pg.example.net:5432/klarix, Ziel {harness.File}.", StringComparison.Ordinal));
        Assert.Contains(harness.Info, l => l == $"PostgreSQL-Datenbank ist auf dem letzten Stand ({FakeSource.AllMigrations[^1]}).");
        Assert.Contains(harness.Info, l => l.StartsWith("Tabelle Users: 2 Zeilen übernommen und geprüft (Prüfsumme ", StringComparison.Ordinal));
        // One row is "1 Zeile", never "1 Zeilen".
        Assert.Contains(harness.Info, l => l.StartsWith("Tabelle Lenders: 1 Zeile übernommen und geprüft (Prüfsumme ", StringComparison.Ordinal));
        Assert.DoesNotContain(harness.Info, l => l.Contains("1 Zeilen", StringComparison.Ordinal));
        Assert.Equal(19, harness.Info.Count(l => l.StartsWith("Tabelle ", StringComparison.Ordinal) && l.Contains(" übernommen und geprüft (Prüfsumme ")));
        Assert.Contains(harness.Info, l => l.StartsWith($"Übernahme abgeschlossen und geprüft: 19 Tabellen, {SampleRows(source)} Zeilen, Dauer ", StringComparison.Ordinal)
                                           && l.Contains($"Gesamt-Prüfsumme {record.TotalSha256[..12]}. Die Daten liegen jetzt in {harness.File}.")
                                           && l.EndsWith("können entfernt werden, sobald alles stimmt.", StringComparison.Ordinal));
        Assert.Empty(harness.Critical);
        AssertNoPassword(harness);

        // The file is a normal Klarix database: WAL, nothing left over, the activity log names the move once.
        Assert.Equal("wal", (string)DatabaseHarness.Sql(harness.File, "PRAGMA journal_mode;")!);
        Assert.Empty(LooseFiles(dir.Path));
        await using (var db = harness.Context())
        {
            var entry = await db.ActivityLogs.SingleAsync(l => l.Action == LogActions.DatabaseImported, Ct);
            Assert.Null(entry.UserId);
            Assert.Equal("Klarix", entry.Username);
            Assert.Equal(LogCategories.Admin, entry.Category);
            Assert.Equal($"aus PostgreSQL pg.example.net:5432/klarix übernommen: 19 Tabellen, {SampleRows(source)} Zeilen, geprüft", entry.Detail);
        }
    }

    private static List<object?[]> Ordered(FakeSource source, ImportTable table)
    {
        var key = table.Columns.ToList().FindIndex(c => c.Name == table.PrimaryKey);
        return source.Rows[table.Name].OrderBy(r => Convert.ToInt64(r[key])).ToList();
    }

    private static object? Normalize(object? value) => value switch
    {
        decimal d => ImportChecksum.DecimalText(d),
        byte[] b => Convert.ToHexString(b),
        _ => value,
    };

    [Fact]
    public async Task The_next_start_compares_PostgreSQL_and_logs_nothing_twice()
    {
        using var dir = new TempDir();
        var source = Sample();
        ImportHarness.StartOnce(dir.Path, source);

        using var harness = new ImportHarness(dir.Path, source);
        Assert.True(await harness.StartAsync(), harness.AllText);

        var record = harness.Record()!;
        Assert.Contains(harness.Info, l => l == $"PostgreSQL pg.example.net:5432/klarix ist seit der Übernahme am {record.ImportedAtText} unverändert. Die DB_*-Angaben werden nicht mehr gebraucht.");
        Assert.True(harness.Status.PostgresUnchanged);
        Assert.Equal([ImportPurpose.Import, ImportPurpose.Compare], source.Purposes);
        await using var db = harness.Context();
        Assert.Equal(1, await db.ActivityLogs.CountAsync(l => l.Action == LogActions.DatabaseImported, Ct));
        AssertNoPassword(harness);
    }

    [Fact]
    public async Task The_record_has_the_documented_shape_and_no_password()
    {
        using var dir = new TempDir();
        ImportHarness.StartOnce(dir.Path, Sample());

        var json = (string)DatabaseHarness.Sql(Path.Combine(dir.Path, DatabaseLocation.FileName),
            "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = 'database.import'")!;
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(
            ["schema", "importedAt", "appVersion", "source", "postgresLastMigration", "postgresMigrationsRun", "tables", "totalRows", "totalSha256",
             "durationMs", "reimportToken", "firstStartCompletedAt", "activityLogged"],
            doc.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["host", "port", "database", "user"], doc.RootElement.GetProperty("source").EnumerateObject().Select(p => p.Name));
        Assert.Equal(["name", "rows", "sha256"], doc.RootElement.GetProperty("tables")[0].EnumerateObject().Select(p => p.Name));
        Assert.EndsWith("Z", doc.RootElement.GetProperty("importedAt").GetString());
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("reimportToken").ValueKind);
        Assert.DoesNotContain(ImportHarness.Password, json);
        Assert.Matches("^[0-9a-f]{64}$", doc.RootElement.GetProperty("totalSha256").GetString()!);
    }

    [Fact]
    public async Task The_app_settings_ignore_the_record()
    {
        using var dir = new TempDir();
        using var harness = new ImportHarness(dir.Path, Sample());
        Assert.True(await harness.StartAsync(), harness.AllText);

        var settings = await new AppSettingsService(harness.Services.GetRequiredService<IDbContextFactory<Klarix.Api.Data.AppDbContext>>()).GetAllAsync();
        Assert.True(settings.FeatureGoals);
        Assert.DoesNotContain("database.import", JsonSerializer.Serialize(settings));
    }

    [Fact]
    public async Task The_first_completed_start_is_recorded_once()
    {
        using var dir = new TempDir();
        using var harness = new ImportHarness(dir.Path, Sample());
        Assert.True(await harness.StartAsync(), harness.AllText);

        await harness.FirstStartCompletedAsync();
        var first = harness.Record()!.FirstStartCompletedAt;
        Assert.NotNull(first);
        await Task.Delay(20, Ct);
        await harness.FirstStartCompletedAsync();
        Assert.Equal(first, harness.Record()!.FirstStartCompletedAt);
    }

    [Fact]
    public async Task The_keys_folder_stays_byte_for_byte_untouched()
    {
        using var dir = new TempDir();
        var keys = Directory.CreateDirectory(Path.Combine(dir.Path, "keys")).FullName;
        var content = "<key id=\"invented\">not a real key</key>"u8.ToArray();
        await File.WriteAllBytesAsync(Path.Combine(keys, "key-0000.xml"), content, Ct);

        using var harness = new ImportHarness(dir.Path, Sample());
        Assert.True(await harness.StartAsync(), harness.AllText);

        Assert.Equal(["key-0000.xml"], Directory.EnumerateFiles(keys).Select(Path.GetFileName));
        Assert.Equal(content, await File.ReadAllBytesAsync(Path.Combine(keys, "key-0000.xml"), Ct));
    }

    [Fact]
    public async Task Pending_PostgreSQL_migrations_run_first_and_are_recorded()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.Applied = [FakeSource.AllMigrations[0]];
        using var harness = new ImportHarness(dir.Path, source);

        Assert.True(await harness.StartAsync(), harness.AllText);

        Assert.Equal(1, source.MigrateCalls);
        Assert.Contains(harness.Info, l => l == "PostgreSQL-Datenbank wird auf den letzten Stand gebracht: 1 Migration(en) offen.");
        var record = harness.Record()!;
        Assert.Equal(1, record.PostgresMigrationsRun);
        Assert.Equal(FakeSource.AllMigrations[^1], record.PostgresLastMigration);
    }

    [Fact]
    public async Task A_PostgreSQL_database_without_Klarix_data_gives_a_new_database()
    {
        using var dir = new TempDir();
        var source = new FakeSource { Applied = null };
        using (var harness = new ImportHarness(dir.Path, source))
        {
            Assert.True(await harness.StartAsync(), harness.AllText);
            Assert.Contains(harness.Info, l => l == $"DB_HOST ist gesetzt, aber die PostgreSQL-Datenbank pg.example.net:5432/klarix enthält keine Klarix-Daten. Klarix legt eine neue Datenbank in {harness.File} an; die DB_*-Angaben werden nicht gebraucht.");
            Assert.Equal(DatabaseMarker.KindNew, DatabaseMarker.Read(harness.Location.MarkerPath)!.Kind);
            Assert.Null(harness.Record());
            Assert.Equal(0, source.MigrateCalls);
        }

        using var again = new ImportHarness(dir.Path, source);
        Assert.True(await again.StartAsync(), again.AllText);
        Assert.Contains(again.Warnings, l => l.StartsWith("DB_HOST ist gesetzt, wird aber ignoriert", StringComparison.Ordinal));
    }

    // ---------- failures: one line, nothing published, the next start succeeds ----------

    [Theory]
    [InlineData(ImportStep.Connected)]
    [InlineData(ImportStep.PostgresMigrated)]
    [InlineData(ImportStep.FileCreated)]
    [InlineData(ImportStep.Copied)]
    [InlineData(ImportStep.Verified)]
    public async Task A_failure_after_any_step_leaves_nothing_behind_and_the_next_start_moves_the_data(ImportStep step)
    {
        using var dir = new TempDir();
        var source = Sample();
        var hooks = new ImportHooks { AfterStep = (s, _) => s == step ? throw new InvalidOperationException("simulated failure") : Task.CompletedTask };
        using (var failing = new ImportHarness(dir.Path, source, hooks: hooks))
        {
            Assert.False(await failing.StartAsync());
            var line = Assert.Single(failing.Critical);
            Assert.StartsWith(StartRefusal + "simulated failure. Es wurde keine klarix.db angelegt; die PostgreSQL-Datenbank ist unverändert. Der nächste Start versucht es erneut. Fehler-ID ", line);
            Assert.Matches(@"Fehler-ID [0-9A-F]{10}\.$", line);
            AssertNoPassword(failing);
        }
        Assert.False(File.Exists(Path.Combine(dir.Path, DatabaseLocation.FileName)));
        Assert.False(File.Exists(Path.Combine(dir.Path, DatabaseLocation.MarkerFileName)));
        Assert.Empty(LooseFiles(dir.Path));

        using var next = new ImportHarness(dir.Path, source);
        Assert.True(await next.StartAsync(), next.AllText);
        Assert.Equal(SampleRows(source), next.Record()!.TotalRows);
    }

    [Fact]
    public async Task A_failure_after_PostgreSQL_was_migrated_says_so()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.Applied = [FakeSource.AllMigrations[0]];
        var hooks = new ImportHooks { AfterStep = (s, _) => s == ImportStep.Copied ? throw new InvalidOperationException("simulated failure") : Task.CompletedTask };
        using var harness = new ImportHarness(dir.Path, source, hooks: hooks);

        Assert.False(await harness.StartAsync());
        Assert.Contains("die PostgreSQL-Datenbank ist unverändert, bis auf 1 ausgeführte Migration(en). Der nächste Start", Assert.Single(harness.Critical));
    }

    [Fact]
    public async Task A_crash_after_the_verified_file_was_renamed_is_finished_by_the_next_start()
    {
        using var dir = new TempDir();
        var source = Sample();
        var hooks = new ImportHooks { AfterStep = (s, _) => s == ImportStep.Ready ? throw new InvalidOperationException("power loss") : Task.CompletedTask };
        using (var crashing = new ImportHarness(dir.Path, source, hooks: hooks))
            Assert.False(await crashing.StartAsync());
        Assert.Equal(["klarix.db.import.ready"], LooseFiles(dir.Path));
        Assert.False(File.Exists(Path.Combine(dir.Path, DatabaseLocation.FileName)));

        using var next = new ImportHarness(dir.Path, source);
        Assert.True(await next.StartAsync(), next.AllText);
        Assert.Contains(next.Info, l => l == $"Eine bereits geprüfte Übernahme (klarix.db.import.ready) wird als {next.File} veröffentlicht.");
        Assert.Empty(LooseFiles(dir.Path));
        Assert.Equal(DatabaseMarker.KindImport, DatabaseMarker.Read(next.Location.MarkerPath)!.Kind);
        Assert.True(next.Status.PostgresUnchanged);
    }

    [Fact]
    public async Task Leftovers_of_a_crash_during_the_copy_are_removed_and_the_move_starts_over()
    {
        using var dir = new TempDir();
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "klarix.db.import.tmp"), "half a file", Ct);
        await File.WriteAllTextAsync(Path.Combine(dir.Path, "klarix.db.import.tmp-journal"), "journal", Ct);

        using var harness = new ImportHarness(dir.Path, Sample());
        Assert.True(await harness.StartAsync(), harness.AllText);
        Assert.Contains(harness.Info, l => l == "Reste einer abgebrochenen Übernahme entfernt: klarix.db.import.tmp, klarix.db.import.tmp-journal.");
        Assert.Empty(LooseFiles(dir.Path));
    }

    [Fact]
    public async Task A_changed_cell_in_the_copy_is_caught_by_the_checksum()
    {
        using var dir = new TempDir();
        var hooks = new ImportHooks
        {
            AfterStep = (s, path) =>
            {
                if (s == ImportStep.Copied) DatabaseHarness.Sql(path, "UPDATE \"Users\" SET \"DisplayName\" = 'tampered' WHERE \"Id\" = 3");
                return Task.CompletedTask;
            },
        };
        using var harness = new ImportHarness(dir.Path, Sample(), hooks: hooks);

        Assert.False(await harness.StartAsync());
        Assert.Matches(@"fehlgeschlagen: Tabelle Users: der Inhalt weicht ab \(Prüfsumme PostgreSQL [0-9a-f]{12}, neue Datei [0-9a-f]{12}\)\. Es wurde keine klarix\.db angelegt",
            Assert.Single(harness.Critical));
        Assert.False(File.Exists(harness.File));
        Assert.Empty(LooseFiles(dir.Path));
    }

    [Fact]
    public async Task A_missing_row_in_the_copy_is_caught_by_the_row_count()
    {
        using var dir = new TempDir();
        var hooks = new ImportHooks
        {
            AfterStep = (s, path) =>
            {
                if (s == ImportStep.Copied) DatabaseHarness.Sql(path, "DELETE FROM \"Accounts\" WHERE \"Id\" = 2");
                return Task.CompletedTask;
            },
        };
        using var harness = new ImportHarness(dir.Path, Sample(), hooks: hooks);

        Assert.False(await harness.StartAsync());
        Assert.Contains("fehlgeschlagen: Tabelle Accounts: 2 Zeilen in PostgreSQL, 1 in der neuen Datei. Es wurde", Assert.Single(harness.Critical));
    }

    [Fact]
    public async Task An_orphaned_reference_fails_the_foreign_key_check()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.Add("Accounts", ("Id", 9), ("UserId", 99), ("Name", "verwaist"));
        using var harness = new ImportHarness(dir.Path, source);

        Assert.False(await harness.StartAsync());
        Assert.Contains("fehlgeschlagen: Fremdschlüssel verletzt in Accounts (1 Zeile). Es wurde", Assert.Single(harness.Critical));
        Assert.False(File.Exists(harness.File));
    }

    public static TheoryData<string, string> SchemaDifferences => new()
    {
        { "missing-table", "die Tabelle Budgets fehlt in PostgreSQL" },
        { "extra-column", "die Spalte Users.Shoe gibt es nur in PostgreSQL" },
        { "missing-column", "die Spalte Users.Email gibt es nur in der neuen Datei" },
        { "other-type", "die Spalte Accounts.CurrentBalance hat in PostgreSQL den Typ double precision, erwartet numeric" },
    };

    [Theory]
    [MemberData(nameof(SchemaDifferences))]
    public async Task A_schema_that_differs_from_the_import_schema_stops_the_move(string difference, string cause)
    {
        using var dir = new TempDir();
        var source = Sample();
        switch (difference)
        {
            case "missing-table": source.Columns.Remove("Budgets"); break;
            case "extra-column": source.Columns["Users"] = [.. source.Columns["Users"], new SourceColumn("Shoe", "text")]; break;
            case "missing-column": source.Columns["Users"] = source.Columns["Users"].Where(c => c.Name != "Email").ToList(); break;
            case "other-type":
                source.Columns["Accounts"] = source.Columns["Accounts"].Select(c => c.Name == "CurrentBalance" ? c with { DataType = "double precision" } : c).ToList();
                break;
        }
        using var harness = new ImportHarness(dir.Path, source);

        Assert.False(await harness.StartAsync());
        Assert.Contains(StartRefusal + cause + ".", Assert.Single(harness.Critical));
    }

    [Fact]
    public async Task Tables_that_do_not_belong_to_Klarix_are_only_named()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.Columns["zz_notes"] = [new SourceColumn("Id", "integer")];
        source.Columns["__EFMigrationsHistory"] = [new SourceColumn("MigrationId", "character varying")];
        using var harness = new ImportHarness(dir.Path, source);

        Assert.True(await harness.StartAsync(), harness.AllText);
        Assert.Contains(harness.Warnings, l => l == "PostgreSQL enthält Tabellen, die nicht zu Klarix gehören; sie werden nicht übernommen: zz_notes.");
    }

    [Fact]
    public async Task A_database_of_a_newer_version_is_refused()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.Applied = [.. FakeSource.AllMigrations, "20990101000000_FromTheFuture"];
        using var harness = new ImportHarness(dir.Path, source);

        Assert.False(await harness.StartAsync());
        Assert.Contains(StartRefusal + "die PostgreSQL-Datenbank stammt von einer neueren Klarix-Version (Migration 20990101000000_FromTheFuture ist hier unbekannt).",
            Assert.Single(harness.Critical));
        Assert.Equal(0, source.MigrateCalls);
    }

    [Fact]
    public async Task Too_little_space_stops_the_move_before_anything_is_written()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.SizeBytes = 1L << 60;
        using var harness = new ImportHarness(dir.Path, source);

        Assert.False(await harness.StartAsync());
        Assert.Matches(@"fehlgeschlagen: zu wenig Platz im Datenordner: \d+ MB nötig, \d+ MB frei\. Es wurde", Assert.Single(harness.Critical));
        Assert.Equal(0, source.MigrateCalls);
    }

    [Fact]
    public async Task An_unreachable_server_is_named_and_the_password_never_appears()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.OpenError = FakeSource.Unreachable;
        using var harness = new ImportHarness(dir.Path, source);

        Assert.False(await harness.StartAsync());
        Assert.Contains(StartRefusal + "PostgreSQL ist nicht erreichbar (Connection refused).", Assert.Single(harness.Critical));
        AssertNoPassword(harness);
    }

    [Fact]
    public async Task An_invalid_DB_PORT_is_named_with_its_value()
    {
        using var dir = new TempDir();
        using var harness = new ImportHarness(dir.Path, Sample(), new Dictionary<string, string?> { ["DB_PORT"] = "54x" });

        Assert.False(await harness.StartAsync());
        Assert.StartsWith("Start abgebrochen: Die Übernahme aus PostgreSQL (pg.example.net:54x/klarix) ist fehlgeschlagen: DB_PORT ist keine gültige Portnummer (1-65535): \"54x\".",
            Assert.Single(harness.Critical));
    }

    // ---------- after the move: comparison (R5), automatic and requested re-import (R4) ----------

    [Fact]
    public async Task A_change_in_PostgreSQL_before_anyone_used_the_file_moves_the_data_again()
    {
        using var dir = new TempDir();
        var source = Sample();
        ImportHarness.StartOnce(dir.Path, source);
        source.Add("Accounts", ("Id", 5), ("UserId", 1), ("Name", "später angelegt"));

        using var harness = new ImportHarness(dir.Path, source);
        Assert.True(await harness.StartAsync(), harness.AllText);

        var replaced = Assert.Single(LooseFiles(dir.Path));
        Assert.Matches(@"^klarix\.db\.replaced-\d{8}-\d{6}$", replaced);
        Assert.Contains(harness.Info, l => l == $"PostgreSQL wurde nach der Übernahme geändert, die bisherige klarix.db wurde aber nie benutzt: Klarix übernimmt die Daten neu. Die bisherige Datei bleibt als {replaced} erhalten.");
        Assert.False(harness.Status.PostgresUnchanged);
        Assert.Equal(3L, DatabaseHarness.Sql(harness.File, "SELECT COUNT(*) FROM \"Accounts\""));
        Assert.Equal(2L, DatabaseHarness.Sql(Path.Combine(dir.Path, replaced), "SELECT COUNT(*) FROM \"Accounts\""));
        Assert.Equal(SampleRows(source), harness.Record()!.TotalRows);
    }

    [Fact]
    public async Task A_change_in_PostgreSQL_after_the_file_was_used_stops_the_start_and_says_both_ways_out()
    {
        using var dir = new TempDir();
        var source = Sample();
        using (var first = new ImportHarness(dir.Path, source))
        {
            Assert.True(await first.StartAsync(), first.AllText);
            await first.FirstStartCompletedAsync();
        }
        var before = await File.ReadAllBytesAsync(Path.Combine(dir.Path, DatabaseLocation.FileName), Ct);
        source.Add("Accounts", ("Id", 5), ("UserId", 1), ("Name", "von der alten Version"));

        using (var harness = new ImportHarness(dir.Path, source))
        {
            Assert.False(await harness.StartAsync());
            var record = harness.Record()!;
            Assert.Equal(
                $"Start abgebrochen: Die PostgreSQL-Datenbank pg.example.net:5432/klarix wurde nach der Übernahme am {record.ImportedAtText} noch geändert (Accounts: 2 → 3 Zeilen). " +
                "Vermutlich lief zwischendurch eine ältere Klarix-Version. Klarix entscheidet nicht selbst, welche Daten gelten. Daten aus SQLite behalten: DB_HOST und die übrigen DB_*-Angaben entfernen. " +
                "Daten aus PostgreSQL neu übernehmen: KLARIX_POSTGRES_REIMPORT auf das heutige Datum setzen (die jetzige klarix.db bleibt als klarix.db.replaced-<Zeit> erhalten).",
                Assert.Single(harness.Critical));
            Assert.False(harness.Status.PostgresUnchanged);
        }
        Assert.Empty(LooseFiles(dir.Path));

        // Different content with the same row count is named as such.
        source.Rows["Accounts"].RemoveAt(source.Rows["Accounts"].Count - 1);
        source.Rows["Accounts"][0][2] = "umbenannt";
        using (var harness = new ImportHarness(dir.Path, source))
        {
            Assert.False(await harness.StartAsync());
            Assert.Contains("noch geändert (Accounts: anderer Inhalt).", Assert.Single(harness.Critical));
        }

        // KLARIX_POSTGRES_REIMPORT takes PostgreSQL's data once; the used file is kept.
        var token = new Dictionary<string, string?> { [DatabaseStartup.ReimportVariable] = "2026-12-03" };
        using (var harness = new ImportHarness(dir.Path, source, token))
        {
            Assert.True(await harness.StartAsync(), harness.AllText);
            var replaced = Assert.Single(LooseFiles(dir.Path));
            Assert.Contains(harness.Info, l => l == $"KLARIX_POSTGRES_REIMPORT=2026-12-03: Die Daten werden neu aus PostgreSQL übernommen. Die bisherige Datei bleibt als {replaced} erhalten.");
            Assert.Equal(before, await File.ReadAllBytesAsync(Path.Combine(dir.Path, replaced), Ct));
            var record = harness.Record()!;
            Assert.Equal("2026-12-03", record.ReimportToken);
            Assert.Null(record.FirstStartCompletedAt);
            Assert.Equal("umbenannt", DatabaseHarness.Sql(harness.File, "SELECT \"Name\" FROM \"Accounts\" WHERE \"Id\" = 1"));
        }

        // The variable left in place does nothing more.
        using (var harness = new ImportHarness(dir.Path, source, token))
        {
            Assert.True(await harness.StartAsync(), harness.AllText);
            Assert.DoesNotContain(harness.Info, l => l.StartsWith("KLARIX_POSTGRES_REIMPORT=", StringComparison.Ordinal));
            Assert.True(harness.Status.PostgresUnchanged);
            Assert.Single(LooseFiles(dir.Path));
        }
    }

    [Fact]
    public async Task A_failed_re_import_keeps_the_current_file_in_use()
    {
        using var dir = new TempDir();
        var source = Sample();
        ImportHarness.StartOnce(dir.Path, source);
        var file = Path.Combine(dir.Path, DatabaseLocation.FileName);
        var before = await File.ReadAllBytesAsync(file, Ct);

        source.OpenError = FakeSource.Unreachable;
        using (var harness = new ImportHarness(dir.Path, source, new Dictionary<string, string?> { [DatabaseStartup.ReimportVariable] = "nochmal" }))
        {
            Assert.False(await harness.StartAsync());
            Assert.Contains(StartRefusal + "PostgreSQL ist nicht erreichbar (Connection refused).", Assert.Single(harness.Critical));
        }
        Assert.Equal(before, await File.ReadAllBytesAsync(file, Ct));
        Assert.Empty(LooseFiles(dir.Path));
    }

    [Fact]
    public async Task An_unreachable_PostgreSQL_at_the_comparison_is_only_a_warning()
    {
        using var dir = new TempDir();
        var source = Sample();
        ImportHarness.StartOnce(dir.Path, source);
        source.OpenError = FakeSource.Unreachable;

        using var harness = new ImportHarness(dir.Path, source);
        Assert.True(await harness.StartAsync(), harness.AllText);
        Assert.Contains(harness.Warnings, l => l == "PostgreSQL pg.example.net:5432/klarix ist nicht erreichbar; der Vergleich mit dem Stand der Übernahme entfällt bei diesem Start (PostgreSQL ist nicht erreichbar (Connection refused)).");
        Assert.Null(harness.Status.PostgresUnchanged);
        AssertNoPassword(harness);
    }

    [Fact]
    public async Task Removing_DB_HOST_ends_the_comparison()
    {
        using var dir = new TempDir();
        var source = Sample();
        ImportHarness.StartOnce(dir.Path, source);

        using var harness = new ImportHarness(dir.Path, source, new Dictionary<string, string?> { ["DB_HOST"] = "" });
        Assert.True(await harness.StartAsync(), harness.AllText);
        Assert.Equal([ImportPurpose.Import], source.Purposes);
        Assert.Null(harness.Status.PostgresUnchanged);
    }

    // ---------- the command "import" and the probe ----------

    private static async Task<(int Exit, ListLoggerProvider Log)> CommandAsync(string dataRoot, FakeSource source, string[] args,
        IDictionary<string, string?>? settings = null)
    {
        var all = new Dictionary<string, string?>
        {
            ["DB_HOST"] = FakeSource.Host, ["DB_NAME"] = FakeSource.Database, ["DB_USER"] = FakeSource.User, ["DB_PASSWORD"] = ImportHarness.Password,
        };
        foreach (var (k, v) in settings ?? new Dictionary<string, string?>()) all[k] = v;
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(all).Build();
        var log = new ListLoggerProvider();
        var exit = await Klarix.Api.Data.PostgresImportRegistration.RunImportCommandAsync(args, new DatabaseLocation(dataRoot), configuration, services =>
        {
            services.AddLogging(b => b.AddProvider(log));
            services.AddSingleton<IImportSourceFactory>(new FakeSourceFactory(source));
        }, Ct);
        SqliteConnections.ClearPool(Path.Combine(dataRoot, DatabaseLocation.FileName));
        return (exit, log);
    }

    [Fact]
    public async Task The_probe_checks_everything_into_its_own_file_and_changes_nothing()
    {
        using var dir = new TempDir();
        var source = Sample();

        var (exit, log) = await CommandAsync(dir.Path, source, ["--probe"]);

        Assert.Equal(0, exit);
        var probe = Assert.Single(Directory.EnumerateFiles(dir.Path, "klarix-probe-*.db"));
        Assert.Matches(@"klarix-probe-\d{8}-\d{6}\.db$", probe);
        Assert.False(File.Exists(Path.Combine(dir.Path, DatabaseLocation.FileName)));
        Assert.False(File.Exists(Path.Combine(dir.Path, DatabaseLocation.MarkerFileName)));
        Assert.Equal(0, source.MigrateCalls);
        var info = log.Lines(Microsoft.Extensions.Logging.LogLevel.Information);
        Assert.Equal(19, info.Count(l => l.StartsWith("Tabelle ", StringComparison.Ordinal) && l.Contains(" übernommen und geprüft (Prüfsumme ")));
        Assert.Contains(info, l => l.StartsWith($"Probelauf abgeschlossen und geprüft: 19 Tabellen, {SampleRows(source)} Zeilen, Dauer ", StringComparison.Ordinal)
                                   && l.EndsWith($"Probedatei {probe}; PostgreSQL und klarix.db wurden nicht verändert.", StringComparison.Ordinal));
        Assert.DoesNotContain(log.All, l => l.Contains(ImportHarness.Password, StringComparison.Ordinal));
        Assert.Equal(0L, DatabaseHarness.Sql(probe, "SELECT COUNT(*) FROM \"SystemSettings\" WHERE \"Key\" = 'database.import'"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task The_probe_stops_with_exit_code_2_when_PostgreSQL_has_pending_migrations()
    {
        using var dir = new TempDir();
        var source = Sample();
        source.Applied = [FakeSource.AllMigrations[0]];

        var (exit, log) = await CommandAsync(dir.Path, source, ["--probe"]);

        Assert.Equal(2, exit);
        Assert.Equal(0, source.MigrateCalls);
        Assert.Contains(log.Lines(Microsoft.Extensions.Logging.LogLevel.Warning), l => l ==
            "Die PostgreSQL-Datenbank ist auf einem älteren Stand (1 Migration(en) offen). Der Probelauf ändert nichts an PostgreSQL und endet deshalb; die echte Übernahme bringt sie zuerst auf den letzten Stand.");
        Assert.Empty(Directory.EnumerateFiles(dir.Path, "*.db*"));
    }

    [Fact]
    public async Task The_import_command_moves_once_and_then_has_nothing_to_do()
    {
        using var dir = new TempDir();
        var source = Sample();

        Assert.Equal(0, (await CommandAsync(dir.Path, source, [])).Exit);
        Assert.True(File.Exists(Path.Combine(dir.Path, DatabaseLocation.FileName)));
        Assert.Equal(DatabaseMarker.KindImport, DatabaseMarker.Read(Path.Combine(dir.Path, DatabaseLocation.MarkerFileName))!.Kind);

        var (exit, log) = await CommandAsync(dir.Path, source, []);
        Assert.Equal(3, exit);
        Assert.Contains(log.Lines(Microsoft.Extensions.Logging.LogLevel.Information), l => l == $"Es gibt schon eine klarix.db in {Path.GetFullPath(dir.Path)}; nichts zu tun.");
    }

    [Fact]
    public async Task The_import_command_needs_DB_HOST_a_free_data_folder_and_known_arguments()
    {
        using var dir = new TempDir();
        var source = Sample();

        Assert.Equal(1, (await CommandAsync(dir.Path, source, [], new Dictionary<string, string?> { ["DB_HOST"] = "" })).Exit);
        Assert.Equal(1, (await CommandAsync(dir.Path, source, ["--everything"])).Exit);

        using var holder = new SingleInstanceLock(new DatabaseLocation(dir.Path));
        Assert.True(holder.TryAcquire());
        var (exit, log) = await CommandAsync(dir.Path, source, []);
        Assert.Equal(1, exit);
        Assert.Contains(log.Lines(Microsoft.Extensions.Logging.LogLevel.Critical), l => l.Contains("Sperrdatei klarix.lock"));
        Assert.False(File.Exists(Path.Combine(dir.Path, DatabaseLocation.FileName)));
    }
}
