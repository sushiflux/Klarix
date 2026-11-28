using System.Data.Common;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OtpNet;

namespace Klarix.Api.Tests.Services;

// Service-level regression tests of the wave 7 security fixes on the production model (SQLite):
// 2FA re-setup (review HIGH 1), second-factor reset (HIGH 2), session cache race (LOW 7), refresh
// rotation against "end all sessions" (LOW 8), tolerant start-up (MEDIUM 5), username
// normalisation (review hint) and partial app settings (pentest H4).
public sealed class SecurityWave7ServiceTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteDb _db = new();
    private readonly EncryptionService _encryption = new(TestConfig.Of(("Encryption:Key", "wave7-test-key-" + new string('k', 40))));
    private readonly UserSecurityCache _cache;
    private readonly StepUpService _stepUp = new();
    private readonly RefreshTokenService _refresh;
    private readonly TwoFactorService _twoFactor;

    public SecurityWave7ServiceTests()
    {
        _cache = new UserSecurityCache(_db.Factory, new MemoryCache(new MemoryCacheOptions()));
        var log = new ActivityLogService(_db.Factory, new HttpContextAccessor(), NullLogger<ActivityLogService>.Instance);
        _refresh = new RefreshTokenService(_db.Factory, NullLogger<RefreshTokenService>.Instance, log, _cache, _stepUp);
        _twoFactor = new TwoFactorService(_db.Factory, _encryption, new AppSettingsService(_db.Factory), _cache, _refresh);
    }

    public void Dispose() => _db.Dispose();

    private ApplicationUser Reload(int id)
    {
        using var db = _db.Create();
        return db.Users.AsNoTracking().Single(u => u.Id == id);
    }

    private static string Code(string base32, int stepOffset = 0) =>
        new Totp(Base32Encoding.ToBytes(base32)).ComputeTotp(DateTime.UtcNow.AddSeconds(30 * stepOffset));

    // ---------- 2FA re-setup (review HIGH 1) ----------

    [Fact]
    public async Task A_first_setup_is_only_pending_until_confirmed()
    {
        var user = _db.AddUser("anna");
        var setup = await _twoFactor.SetupAsync(user.Id, "anna");

        var pending = Reload(user.Id);
        Assert.False(pending.TwoFactorEnabled);
        Assert.Null(pending.TwoFactorSecret);
        Assert.NotNull(pending.TwoFactorPendingSecret);
        Assert.Equal((false, true), await _twoFactor.StatusAsync(user.Id));

        var confirm = await _twoFactor.ConfirmAsync(user.Id, Code(setup.ManualEntryKey));
        Assert.True(confirm.Success);
        Assert.False(confirm.Replaced);
        var active = Reload(user.Id);
        Assert.True(active.TwoFactorEnabled);
        Assert.Null(active.TwoFactorPendingSecret);
        Assert.Equal(setup.ManualEntryKey, _encryption.Decrypt(active.TwoFactorSecret!));
    }

    [Fact]
    public async Task Starting_a_new_setup_keeps_the_active_TOTP_valid_until_the_new_one_is_confirmed()
    {
        var user = _db.AddUser("bert");
        var first = await _twoFactor.SetupAsync(user.Id, "bert");
        var firstCodes = await _twoFactor.ConfirmAsync(user.Id, Code(first.ManualEntryKey));

        var second = await _twoFactor.SetupAsync(user.Id, "bert");

        // The active factor is untouched: still enabled, same secret, old code accepted.
        var state = Reload(user.Id);
        Assert.True(state.TwoFactorEnabled);
        Assert.Equal(first.ManualEntryKey, _encryption.Decrypt(state.TwoFactorSecret!));
        Assert.Equal((true, true), await _twoFactor.StatusAsync(user.Id));
        Assert.True(await _twoFactor.VerifyAsync(user.Id, Code(first.ManualEntryKey, stepOffset: 1)));
        // ... and the pending secret is no way in.
        Assert.False(await _twoFactor.VerifyAsync(user.Id, Code(second.ManualEntryKey, stepOffset: 1)));

        var confirm = await _twoFactor.ConfirmAsync(user.Id, Code(second.ManualEntryKey));
        Assert.True(confirm.Success);
        Assert.True(confirm.Replaced);
        Assert.Equal(second.ManualEntryKey, _encryption.Decrypt(Reload(user.Id).TwoFactorSecret!));
        // The old recovery codes are void, the new ones work.
        Assert.False(await _twoFactor.VerifyAsync(user.Id, firstCodes.RecoveryCodes![0]));
        Assert.True(await _twoFactor.VerifyAsync(user.Id, confirm.RecoveryCodes![0]));
    }

    [Fact]
    public async Task A_wrong_code_for_the_new_setup_changes_nothing()
    {
        var user = _db.AddUser("carla");
        var first = await _twoFactor.SetupAsync(user.Id, "carla");
        await _twoFactor.ConfirmAsync(user.Id, Code(first.ManualEntryKey));
        await _twoFactor.SetupAsync(user.Id, "carla");

        var confirm = await _twoFactor.ConfirmAsync(user.Id, Code(first.ManualEntryKey));   // code of the OLD secret
        Assert.False(confirm.Success);
        Assert.Equal(ErrorCodes.TwoFactorInvalid, confirm.Error!.Code);
        Assert.Equal(first.ManualEntryKey, _encryption.Decrypt(Reload(user.Id).TwoFactorSecret!));
    }

    [Fact]
    public async Task Confirm_without_a_pending_setup_is_refused_even_while_TOTP_is_active()
    {
        var user = _db.AddUser("dora");
        var setup = await _twoFactor.SetupAsync(user.Id, "dora");
        await _twoFactor.ConfirmAsync(user.Id, Code(setup.ManualEntryKey));

        var again = await _twoFactor.ConfirmAsync(user.Id, Code(setup.ManualEntryKey, 1));
        Assert.False(again.Success);
        Assert.Equal(ErrorCodes.TwoFactorNoSetup, again.Error!.Code);
    }

    // ---------- second-factor reset (review HIGH 2) ----------

    [Fact]
    public async Task An_admin_2FA_reset_removes_TOTP_pending_setup_and_every_passkey_and_ends_the_sessions()
    {
        var user = _db.AddUser("emil");
        var other = _db.AddUser("frida");
        var setup = await _twoFactor.SetupAsync(user.Id, "emil");
        await _twoFactor.ConfirmAsync(user.Id, Code(setup.ManualEntryKey));
        await _twoFactor.SetupAsync(user.Id, "emil");
        _db.Add(new WebAuthnCredential { UserId = user.Id, CredentialId = [1], PublicKey = [1], Name = "Laptop", IsDiscoverable = true });
        _db.Add(new WebAuthnCredential { UserId = user.Id, CredentialId = [2], PublicKey = [2], Name = "Key" });
        _db.Add(new WebAuthnCredential { UserId = other.Id, CredentialId = [3], PublicKey = [3], Name = "Other" });
        var refresh = await _refresh.IssueAsync(user.Id, "198.51.100.1");

        Assert.Equal(2, await _twoFactor.ResetAsync(user.Id));

        var after = Reload(user.Id);
        Assert.False(after.TwoFactorEnabled);
        Assert.Null(after.TwoFactorSecret);
        Assert.Null(after.TwoFactorPendingSecret);
        Assert.Equal(1, after.SessionVersion);
        using var db = _db.Create();
        Assert.False(await db.WebAuthnCredentials.AnyAsync(c => c.UserId == user.Id, Ct));
        Assert.True(await db.WebAuthnCredentials.AnyAsync(c => c.UserId == other.Id, Ct));
        Assert.False((await _refresh.RotateAsync(refresh, "198.51.100.1")).Success);
        Assert.Null(await _twoFactor.ResetAsync(9999));
    }

    // ---------- session cache (review LOW 7) ----------

    // Runs an action right after the first query of a context has been executed, i.e. after the
    // security cache read the (old) state from the database and before it stores the result.
    private sealed class AfterFirstQuery(Action action) : DbCommandInterceptor
    {
        private int _fired;
        public int Queries;

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Queries);
            if (Interlocked.Exchange(ref _fired, 1) == 0) action();
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task A_read_that_overlaps_an_invalidate_is_not_served_from_the_cache_afterwards()
    {
        var user = _db.AddUser("gina");
        UserSecurityCache? cache = null;
        var interceptor = new AfterFirstQuery(() => cache!.Invalidate(user.Id));
        cache = new UserSecurityCache(_db.FactoryWith(interceptor), new MemoryCache(new MemoryCacheOptions()));

        await cache.GetAsync(user.Id);               // reads, an Invalidate lands in between
        var queriesAfterFirst = interceptor.Queries;
        await cache.GetAsync(user.Id);               // must read the database again

        Assert.True(interceptor.Queries > queriesAfterFirst, "the result of a read overlapping Invalidate was cached");
        var cachedNow = interceptor.Queries;
        await cache.GetAsync(user.Id);               // no write since: now it is cached
        Assert.Equal(cachedNow, interceptor.Queries);
    }

    // ---------- refresh rotation (review LOW 8) ----------

    [Fact]
    public async Task A_refresh_token_carries_the_session_version_and_rotation_keeps_it()
    {
        var user = _db.AddUser("hans");
        using (var db = _db.Create())
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionVersion, 4), Ct);
        }
        var raw = await _refresh.IssueAsync(user.Id, "198.51.100.2");
        var rotated = await _refresh.RotateAsync(raw, "198.51.100.2");

        Assert.True(rotated.Success);
        Assert.Equal(4, rotated.SessionVersion);
        using var check = _db.Create();
        Assert.All(await check.RefreshTokens.Where(t => t.UserId == user.Id).ToListAsync(Ct), t => Assert.Equal(4, t.SessionVersion));
    }

    [Fact]
    public async Task A_refresh_token_from_before_an_end_all_sessions_cannot_be_rotated()
    {
        var user = _db.AddUser("ida");
        var raw = await _refresh.IssueAsync(user.Id, "198.51.100.3");
        // The race of the review: the version was bumped, but this token escaped the revoke.
        using (var db = _db.Create())
        {
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionVersion, u => u.SessionVersion + 1), Ct);
        }

        var result = await _refresh.RotateAsync(raw, "198.51.100.3");

        Assert.False(result.Success);
        Assert.Equal(RefreshFailure.Invalid, result.Failure);
        using var check = _db.Create();
        Assert.All(await check.RefreshTokens.Where(t => t.UserId == user.Id).ToListAsync(Ct), t => Assert.NotNull(t.RevokedAt));
    }

    [Fact]
    public async Task Refresh_token_reuse_also_ends_the_access_tokens_and_step_up()
    {
        var user = _db.AddUser("jan");
        var first = await _refresh.IssueAsync(user.Id, "198.51.100.4");
        var second = await _refresh.RotateAsync(first, "198.51.100.4");
        Assert.True(second.Success);
        var stepUpToken = _stepUp.Issue(user.Id);
        // Rotated long ago: presenting it again is theft, not a parallel tab.
        using (var db = _db.Create())
        {
            var old = DateTime.UtcNow.AddMinutes(-10);
            await db.RefreshTokens.Where(t => t.ReplacedByTokenHash != null).ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, old), Ct);
        }

        var reuse = await _refresh.RotateAsync(first, "198.51.100.4");

        Assert.Equal(RefreshFailure.Reused, reuse.Failure);
        Assert.Equal(1, Reload(user.Id).SessionVersion);                       // access tokens carry 0 -> rejected
        Assert.Equal(1, (await _cache.GetAsync(user.Id))!.SessionVersion);       // the cache is not stale
        Assert.False(_stepUp.IsValid(stepUpToken, user.Id));
        Assert.False((await _refresh.RotateAsync(second.RawToken!, "198.51.100.4")).Success);
    }

    [Fact]
    public async Task Logout_revoke_returns_the_owner_once_and_is_idempotent()
    {
        var user = _db.AddUser("kim");
        var raw = await _refresh.IssueAsync(user.Id, "198.51.100.5");

        var first = await _refresh.RevokeAsync(raw);
        Assert.Equal((user.Id, "kim"), first);
        Assert.Null(await _refresh.RevokeAsync(raw));
        Assert.Null(await _refresh.RevokeAsync("unknown-token"));
        Assert.False((await _refresh.RotateAsync(raw, "198.51.100.5")).Success);
    }

    // ---------- tolerant start-up (review MEDIUM 5) ----------

    [Fact]
    public async Task An_undecryptable_bank_login_does_not_stop_the_duplicate_merge()
    {
        var user = _db.AddUser("lena");
        var foreign = new EncryptionService(TestConfig.Of(("Encryption:Key", TestConfig.RandomSecret())));
        var a = _db.Add(new BankConnection { UserId = user.Id, BankName = "A", BlzCode = 1, FinTsUrl = "https://a.example/", EncryptedUsername = _encryption.Encrypt("login"), EncryptedPin = _encryption.Encrypt("1") });
        var b = _db.Add(new BankConnection { UserId = user.Id, BankName = "B", BlzCode = 1, FinTsUrl = "https://a.example/", EncryptedUsername = _encryption.Encrypt("login"), EncryptedPin = _encryption.Encrypt("2") });
        var broken = _db.Add(new BankConnection { UserId = user.Id, BankName = "C", BlzCode = 1, FinTsUrl = "https://a.example/", EncryptedUsername = foreign.Encrypt("login"), EncryptedPin = "not-even-base64!" });
        var garbage = _db.Add(new BankConnection { UserId = user.Id, BankName = "D", BlzCode = 1, FinTsUrl = "https://a.example/", EncryptedUsername = "v1:%%%", EncryptedPin = "x" });
        var log = new CapturingLogger<SecurityWave7ServiceTests>();

        await using (var db = _db.Create())
        {
            await DatabaseSeeder.MergeDuplicateBankConnectionsAsync(db, _encryption, log);
            await DatabaseSeeder.ReencryptLegacySecretsAsync(db, _encryption, log);
        }

        using var check = _db.Create();
        var ids = await check.BankConnections.Select(c => c.Id).ToListAsync(Ct);
        Assert.Contains(a.Id, ids);
        Assert.DoesNotContain(b.Id, ids);       // the readable duplicate was merged
        Assert.Contains(broken.Id, ids);        // the unreadable rows stay untouched
        Assert.Contains(garbage.Id, ids);
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains(broken.Id.ToString()));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains(garbage.Id.ToString()));
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains("login") || e.Message.Contains("not-even-base64"));
    }

    // ---------- username normalisation (review hint) ----------

    [Fact]
    public async Task Normalized_usernames_are_recomputed_with_the_code_rule_so_umlauts_collide()
    {
        // What UPPER(TRIM()) under a C/POSIX collation leaves behind: umlauts not upper-cased.
        var m1 = _db.Add(new ApplicationUser { Username = "müller", NormalizedUsername = "MüLLER", DisplayName = "m", PasswordHash = "x" });
        var m2 = _db.Add(new ApplicationUser { Username = "Müller", NormalizedUsername = "MÜLLER", DisplayName = "M", PasswordHash = "x" });
        var ok = _db.Add(new ApplicationUser { Username = "Zoe", NormalizedUsername = "ZOE", DisplayName = "z", PasswordHash = "x" });
        var log = new CapturingLogger<SecurityWave7ServiceTests>();

        await using (var db = _db.Create()) await DatabaseSeeder.NormalizeUsernamesAsync(db, log);

        Assert.Equal("MÜLLER", Reload(m1.Id).NormalizedUsername);
        Assert.Equal("MÜLLER#" + m2.Id, Reload(m2.Id).NormalizedUsername);
        Assert.Equal("ZOE", Reload(ok.Id).NormalizedUsername);
        Assert.Equal(FieldRules.NormalizeUsername("MÜLLER"), Reload(m1.Id).NormalizedUsername);   // a new "MÜLLER" now collides

        // Second run: nothing left to do.
        log.Entries.Clear();
        await using (var db = _db.Create()) await DatabaseSeeder.NormalizeUsernamesAsync(db, log);
        Assert.Empty(log.Entries);
    }

    // ---------- partial app settings (pentest H4) ----------

    [Fact]
    public void Missing_app_settings_fields_keep_the_stored_value()
    {
        var stored = new AppSettingsDto(true, false, true, true, "Banner", "warning", 12, true, false, true, true, "Wartung", false, "beta");

        Assert.Equal(stored, new AppSettingsUpdateRequest().Merge(stored));
        var changed = new AppSettingsUpdateRequest(FeatureDebts: true, AnnouncementText: "Neu").Merge(stored);
        Assert.Equal(stored with { FeatureDebts = true, AnnouncementText = "Neu" }, changed);
    }

    [Fact]
    public void Validation_runs_on_the_merged_settings()
    {
        var stored = new AppSettingsDto(true, true, true, false, "", "info", 8, false, false, false);
        var merged = new AppSettingsUpdateRequest(AnnouncementEnabled: true).Merge(stored);
        Assert.Contains("announcementText", AppSettingsService.Validate(merged).Keys);
        Assert.Empty(AppSettingsService.Validate(new AppSettingsUpdateRequest(AnnouncementEnabled: true, AnnouncementText: "Hallo").Merge(stored)));
    }
}
