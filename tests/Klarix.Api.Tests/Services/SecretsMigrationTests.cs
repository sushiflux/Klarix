using System.Security.Cryptography;
using System.Text;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Services;

// Start-up migration of stored credentials (bank login/PIN, TOTP secret) to AES-256-GCM with the current key.
public sealed class SecretsMigrationTests : IDisposable
{
    private static readonly string OldKey = TestConfig.RandomSecret();   // keys are generated per test run
    private static readonly string NewKey = TestConfig.RandomSecret();
    private static readonly string PinA = TestSecrets.Value("pin");
    private static readonly string PinB = TestSecrets.Value("pin");
    private static readonly string PinC = TestSecrets.Value("pin");
    private static readonly string TotpSecret = TestSecrets.Value("totp");

    private readonly SqliteDb _db = new();
    private readonly CapturingLogger<SecretsMigrationTests> _log = new();

    public void Dispose() => _db.Dispose();

    private static EncryptionService Service(string key, string? previous = null) =>
        new(TestConfig.Of(("Encryption:Key", key), ("Encryption:PreviousKey", previous)));

    private static string LegacyCbc(string key, string plaintext)
    {
        using var aes = Aes.Create();
        aes.Key = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        aes.GenerateIV();
        var plain = Encoding.UTF8.GetBytes(plaintext);
        return Convert.ToBase64String(aes.IV.Concat(aes.CreateEncryptor().TransformFinalBlock(plain, 0, plain.Length)).ToArray());
    }

    private BankConnection AddConnection(int userId, string username, string pin) =>
        _db.Add(new BankConnection { UserId = userId, BankName = "Testbank", BlzCode = 12345678, FinTsUrl = "https://bank.invalid/fints", EncryptedUsername = username, EncryptedPin = pin });

    private async Task RunAsync(EncryptionService service)
    {
        await using var db = _db.Create();
        await DatabaseSeeder.ReencryptLegacySecretsAsync(db, service, new LoggerAdapter(_log));
    }

    private BankConnection Reload(int id)
    {
        using var db = _db.Create();
        return db.BankConnections.AsNoTracking().Single(b => b.Id == id);
    }

    [Fact]
    public async Task Legacy_CBC_credentials_are_rewritten_as_v1_and_stay_readable()
    {
        var user = _db.AddUser("alice");
        var bc = AddConnection(user.Id, LegacyCbc(NewKey, "bank-login"), LegacyCbc(NewKey, PinA));
        var service = Service(NewKey);

        await RunAsync(service);

        var after = Reload(bc.Id);
        Assert.StartsWith("v1:", after.EncryptedUsername, StringComparison.Ordinal);
        Assert.StartsWith("v1:", after.EncryptedPin, StringComparison.Ordinal);
        Assert.Equal("bank-login", service.Decrypt(after.EncryptedUsername));
        Assert.Equal(PinA, service.Decrypt(after.EncryptedPin));
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("2"));
    }

    [Fact]
    public async Task Values_written_with_the_previous_key_are_rewritten_with_the_current_key()
    {
        var user = _db.AddUser("alice");
        var bc = AddConnection(user.Id, Service(OldKey).Encrypt("login-gcm"), LegacyCbc(OldKey, PinB));
        var service = Service(NewKey, previous: OldKey);

        await RunAsync(service);

        var after = Reload(bc.Id);
        // After the migration the current key alone is enough: the previous key can be removed from the configuration.
        var currentOnly = Service(NewKey);
        Assert.Equal("login-gcm", currentOnly.Decrypt(after.EncryptedUsername));
        Assert.Equal(PinB, currentOnly.Decrypt(after.EncryptedPin));
    }

    [Fact]
    public async Task A_TOTP_secret_is_migrated_too()
    {
        var user = _db.AddUser("alice");
        using (var db = _db.Create())
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TwoFactorSecret, LegacyCbc(NewKey, TotpSecret)), TestContext.Current.CancellationToken);
        var service = Service(NewKey);

        await RunAsync(service);

        await using var check = _db.Create();
        var stored = (await check.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken)).TwoFactorSecret!;
        Assert.StartsWith("v1:", stored, StringComparison.Ordinal);
        Assert.Equal(TotpSecret, service.Decrypt(stored));
    }

    [Fact]
    public async Task A_value_that_cannot_be_decrypted_stays_untouched_and_is_reported_never_lost()
    {
        var user = _db.AddUser("alice");
        var unreadable = Service("some-completely-other-key-" + new string('x', 20)).Encrypt("lost-pin");   // v1 under a key nobody configured
        var readable = LegacyCbc(OldKey, "login");
        var bc = AddConnection(user.Id, readable, unreadable);

        await RunAsync(Service(NewKey, previous: OldKey));   // with a previous key configured, a v1 value under a third key is attempted and fails

        var after = Reload(bc.Id);
        Assert.Equal(unreadable, after.EncryptedPin);                                   // byte-for-byte unchanged
        Assert.StartsWith("v1:", after.EncryptedUsername, StringComparison.Ordinal);    // the readable one is still migrated
        Assert.Contains(_log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Bank-PIN"));
    }

    [Fact]
    public async Task Values_that_are_already_current_are_not_rewritten_and_a_second_run_changes_nothing()
    {
        var user = _db.AddUser("alice");
        var service = Service(NewKey);
        var bc = AddConnection(user.Id, service.Encrypt("login"), service.Encrypt(PinC));
        var before = Reload(bc.Id);

        await RunAsync(service);
        await RunAsync(service);

        var after = Reload(bc.Id);
        Assert.Equal(before.EncryptedUsername, after.EncryptedUsername);
        Assert.Equal(before.EncryptedPin, after.EncryptedPin);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task Other_columns_of_the_row_are_not_touched()
    {
        var user = _db.AddUser("alice");
        var bc = AddConnection(user.Id, LegacyCbc(NewKey, "login"), LegacyCbc(NewKey, PinC));

        await RunAsync(Service(NewKey));

        var after = Reload(bc.Id);
        Assert.Equal("Testbank", after.BankName);
        Assert.Equal(12345678, after.BlzCode);
        Assert.Equal("https://bank.invalid/fints", after.FinTsUrl);
        Assert.Equal(user.Id, after.UserId);
    }

    // The seeder takes a non-generic ILogger; this adapts the capturing test logger.
    private sealed class LoggerAdapter(CapturingLogger<SecretsMigrationTests> inner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            inner.Log(logLevel, eventId, state, exception, formatter);
    }
}
