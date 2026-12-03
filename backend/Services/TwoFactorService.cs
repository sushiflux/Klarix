using System.Security.Cryptography;
using System.Text.Json;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Microsoft.EntityFrameworkCore;
using OtpNet;
using QRCoder;

namespace Klarix.Api.Services;

public record TwoFactorSetupResult(string ManualEntryKey, string QrCodeDataUri);
// Replaced: an already active TOTP was swapped for the new secret (re-setup) instead of switched on.
public record TwoFactorConfirmResult(bool Success, AppError? Error, IReadOnlyList<string>? RecoveryCodes, bool Replaced = false);

public class TwoFactorService(
    IDbContextFactory<AppDbContext> factory, EncryptionService encryption, AppSettingsService appSettings,
    UserSecurityCache securityCache, RefreshTokenService refreshTokens)
{
    private const int RecoveryCodeCount = 10;

    // Shown by the authenticator app next to the code. It only labels the entry (the secret does not change), so
    // entries created under the former product name keep working and keep their old label.
    public const string Issuer = "Klarix";

    // The provisioning URI inside the QR code (key URI format of the authenticator apps).
    public static string OtpAuthUri(string username, string base32Secret) =>
        $"otpauth://totp/{Issuer}:{Uri.EscapeDataString(username)}?secret={base32Secret}&issuer={Issuer}&digits=6&period=30";

    // A (re-)setup only writes the pending secret. The active TOTP (TwoFactorSecret/Enabled) stays
    // untouched and keeps working for login and step-up until ConfirmAsync sees a valid code of the
    // new secret, so a setup that is never finished (or one started from a stolen session) can
    // neither switch 2FA off nor lock the owner out. Starting again only replaces the pending
    // secret. Whether a step-up is needed (TOTP already active) is decided by the controller.
    public async Task<TwoFactorSetupResult> SetupAsync(int userId, string username)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId) ?? throw new InvalidOperationException("User nicht gefunden");

        var secretBytes = KeyGeneration.GenerateRandomKey(20);
        var base32       = Base32Encoding.ToString(secretBytes);

        user.TwoFactorPendingSecret = encryption.Encrypt(base32);
        await db.SaveChangesAsync();

        var otpauthUri = OtpAuthUri(username, base32);

        // PngByteQRCode instead of QRCode/System.Drawing: runs without GDI+ in the Linux container too.
        using var qrGenerator = new QRCodeGenerator();
        using var qrData      = qrGenerator.CreateQrCode(otpauthUri, QRCodeGenerator.ECCLevel.Q);
        var qrPng              = new PngByteQRCode(qrData).GetGraphic(10);

        return new TwoFactorSetupResult(base32, "data:image/png;base64," + Convert.ToBase64String(qrPng));
    }

    public async Task<TwoFactorConfirmResult> ConfirmAsync(int userId, string code)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user?.TwoFactorPendingSecret is null)
            return new TwoFactorConfirmResult(false, new AppError(ErrorCodes.TwoFactorNoSetup, Messages.SecondFactor.NoSetupPending), null);

        var pending = user.TwoFactorPendingSecret;
        var totp    = new Totp(Base32Encoding.ToBytes(encryption.Decrypt(pending)));
        if (!IsTotpFormat(code) || !totp.VerifyTotp(code.Trim(), out var step, new VerificationWindow(1, 1)))
            return new TwoFactorConfirmResult(false, new AppError(ErrorCodes.TwoFactorInvalid, Messages.SecondFactor.SetupCodeInvalid), null);

        var replaced      = user.TwoFactorEnabled;
        var recoveryCodes = GenerateRecoveryCodes();
        // The pending secret becomes the active one; the old secret and its recovery codes are void.
        user.TwoFactorSecret            = pending;
        user.TwoFactorPendingSecret     = null;
        user.TwoFactorEnabled           = true;
        user.TwoFactorLastTimeStep      = step;
        user.TwoFactorRecoveryCodesJson = JsonSerializer.Serialize(recoveryCodes.Select(BCrypt.Net.BCrypt.HashPassword));
        await db.SaveChangesAsync();
        securityCache.Invalidate(userId);

        return new TwoFactorConfirmResult(true, null, recoveryCodes, replaced);
    }

    public async Task<(bool Enabled, bool SetupPending)> StatusAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var state = await db.Users.Where(u => u.Id == userId)
            .Select(u => new { u.TwoFactorEnabled, Pending = u.TwoFactorPendingSecret != null })
            .FirstOrDefaultAsync();
        return (state?.TwoFactorEnabled ?? false, state?.Pending ?? false);
    }

    public async Task<bool> IsEnabledAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.Where(u => u.Id == userId).Select(u => u.TwoFactorEnabled).FirstOrDefaultAsync();
    }

    // Password re-auth instead of only the running session, so a hijacked session cannot quietly
    // switch 2FA off. Refused completely while an administrator requires 2FA instance-wide. Where passkeys cannot be used
    // (the Windows program) it is also refused while the account still has one: with TOTP gone, a passkey would be the only
    // second factor, the sign-in refuses such an account, and a sole administrator could not get back in. The keys can be
    // removed first (that endpoint exists in the program), then TOTP can be turned off.
    public async Task<AppError?> DisableAsync(int userId, string password, bool passkeysAvailable = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user is null) return new AppError(ErrorCodes.NotFound, Messages.Auth.AccountGone, StatusCodes.Status404NotFound);
        if (!BCrypt.Net.BCrypt.Verify(password ?? "", user.PasswordHash)) return new AppError(ErrorCodes.PasswordCurrentWrong, Messages.SecondFactor.PasswordWrong);

        var settings = await appSettings.GetAllAsync();
        if (settings.SecurityRequire2FA) return new AppError(ErrorCodes.TwoFactorRequiredByAdmin, Messages.SecondFactor.RequiredByAdmin, StatusCodes.Status409Conflict);
        if (!passkeysAvailable && await db.WebAuthnCredentials.AnyAsync(c => c.UserId == userId))
            return new AppError(ErrorCodes.TwoFactorBlockedByPasskey, Messages.SecondFactor.DisableBlockedByPasskey, StatusCodes.Status409Conflict);

        user.TwoFactorEnabled           = false;
        user.TwoFactorSecret            = null;
        user.TwoFactorPendingSecret     = null;
        user.TwoFactorRecoveryCodesJson = null;
        user.TwoFactorLastTimeStep      = null;
        await db.SaveChangesAsync();
        securityCache.Invalidate(userId);
        return null;
    }

    // Admin reset (lost phone, lost security key) — no password check here; the controller requires
    // the AdminOnly policy plus step-up. Resets every second factor of the account: TOTP (active and
    // pending) and all passkeys and security keys, because a leftover passkey would keep a
    // passwordless way in. Ends all sessions of the affected user: existing sessions must not
    // outlive the reset of their second factor. Returns null when the user does not exist, else the
    // number of removed WebAuthn credentials.
    public async Task<int?> ResetAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user is null) return null;
        user.TwoFactorEnabled           = false;
        user.TwoFactorSecret            = null;
        user.TwoFactorPendingSecret     = null;
        user.TwoFactorRecoveryCodesJson = null;
        user.TwoFactorLastTimeStep      = null;
        user.SessionVersion++;
        await db.SaveChangesAsync();
        var removedCredentials = await db.WebAuthnCredentials.Where(c => c.UserId == userId).ExecuteDeleteAsync();
        await refreshTokens.RevokeAllForUserAsync(userId);
        securityCache.Invalidate(userId);
        return removedCredentials;
    }

    // Second login step: accepts the 6-digit TOTP code or one of the recovery codes (single use,
    // removed from the stored list on success). Only the active secret counts, never a pending one.
    //
    // Replay protection: a TOTP code is only accepted for a time step strictly later than the
    // last accepted one. Check and set are one conditional UPDATE, so two concurrent requests
    // with the same intercepted code cannot both pass. Recovery codes use the same pattern on
    // the stored JSON (UPDATE ... WHERE json = old json).
    public async Task<bool> VerifyAsync(int userId, string code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > FieldRules.CodeMaxLength) return false;
        code = code.Trim();

        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user?.TwoFactorSecret is null || !user.TwoFactorEnabled) return false;

        if (IsTotpFormat(code))
        {
            var secret = encryption.Decrypt(user.TwoFactorSecret);
            var totp   = new Totp(Base32Encoding.ToBytes(secret));
            if (!totp.VerifyTotp(code, out var step, new VerificationWindow(1, 1))) return false;
            var accepted = await db.Users
                .Where(u => u.Id == userId && (u.TwoFactorLastTimeStep == null || u.TwoFactorLastTimeStep < step))
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.TwoFactorLastTimeStep, step));
            return accepted == 1;
        }

        if (user.TwoFactorRecoveryCodesJson is null) return false;
        var oldJson = user.TwoFactorRecoveryCodesJson;
        var hashes = JsonSerializer.Deserialize<List<string>>(oldJson) ?? [];
        var matchIndex = hashes.FindIndex(h => BCrypt.Net.BCrypt.Verify(code.ToUpperInvariant(), h));
        if (matchIndex < 0) return false;

        hashes.RemoveAt(matchIndex);
        var newJson = JsonSerializer.Serialize(hashes);
        var consumed = await db.Users
            .Where(u => u.Id == userId && u.TwoFactorRecoveryCodesJson == oldJson)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TwoFactorRecoveryCodesJson, newJson));
        return consumed == 1;
    }

    private static bool IsTotpFormat(string? code) =>
        code is not null && code.Trim().Length == 6 && code.Trim().All(char.IsAsciiDigit);

    private static List<string> GenerateRecoveryCodes()
    {
        var codes = new List<string>(RecoveryCodeCount);
        for (var i = 0; i < RecoveryCodeCount; i++)
        {
            var bytes = RandomNumberGenerator.GetBytes(5);
            var raw   = Convert.ToHexString(bytes); // 10 upper-case hex chars, no Base32/Base64 look-alikes
            codes.Add($"{raw[..5]}-{raw[5..]}");
        }
        return codes;
    }
}
