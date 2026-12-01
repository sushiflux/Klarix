using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public class AuthService(IDbContextFactory<AppDbContext> factory)
{
    // Verified against when the username does not exist, so an unknown name costs the same BCrypt
    // work as a wrong password and response timing does not reveal which accounts exist.
    // Generated once per process with the library's default work factor.
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"));

    public async Task<ApplicationUser?> ValidateAsync(string username, string password)
    {
        await using var db = await factory.CreateDbContextAsync();
        var trimmed    = username.Trim();
        var canonical  = FieldRules.CanonicalUsername(trimmed);
        var normalized = FieldRules.NormalizeUsername(trimmed);
        // Exact match first: installations from before the case-insensitive and NFKC rules may still
        // hold names that differ from another account only in case or as look-alikes (fullwidth
        // letters); each of them must keep logging in with its own exact name. Then the canonical
        // (NFKC) form, then the case-insensitive key, so the fullwidth form of "pt-bert" signs in to
        // the account "pt-bert".
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == trimmed)
                ?? (canonical != trimmed ? await db.Users.FirstOrDefaultAsync(u => u.Username == canonical) : null)
                ?? await db.Users.FirstOrDefaultAsync(u => u.NormalizedUsername == normalized);

        var ok = BCrypt.Net.BCrypt.Verify(password, user?.PasswordHash ?? DummyHash);
        if (user is null || !ok) return null;

        // Installations updated from before the first-run setup may still have the old
        // auto-created admin/admin account; force a password change instead of running on with
        // default credentials.
        if (user.Username == "admin" && password == "admin" && !user.MustChangePassword)
            user.MustChangePassword = true;

        user.LastLoginAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return user;
    }

    public async Task<ApplicationUser?> GetByIdAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.FindAsync(id);
    }

    public async Task<bool> VerifyPasswordAsync(int userId, string password)
    {
        await using var db = await factory.CreateDbContextAsync();
        var hash = await db.Users.Where(u => u.Id == userId).Select(u => u.PasswordHash).FirstOrDefaultAsync();
        var ok = BCrypt.Net.BCrypt.Verify(password, hash ?? DummyHash);
        return hash is not null && ok;
    }

    // First run: while the Users table is completely empty, the frontend shows the setup screen
    // (setup code + first admin account) instead of the login form.
    public async Task<bool> IsSetupRequiredAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return !await db.Users.AnyAsync();
    }
}
