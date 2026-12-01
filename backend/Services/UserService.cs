using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Dtos;
using Klarix.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

public class UserService(
    IDbContextFactory<AppDbContext> factory,
    AppSettingsService appSettings,
    RefreshTokenService refreshTokens,
    UserSecurityCache securityCache,
    StepUpService stepUp,
    Klarix.Api.Versioning.VersionService version)
{
    private static readonly string[] ValidRoles = ["Benutzer", "Administrator"];

    private static AppError UsernameTaken() =>
        new(ErrorCodes.UsernameTaken, "Benutzername ist bereits vergeben.", StatusCodes.Status409Conflict);

    private static UserDto ToDto(ApplicationUser u) =>
        new(u.Id, u.Username, u.DisplayName, u.Email, u.Role, u.CreatedAt, u.LastLoginAt, u.MustChangePassword, u.CountdownEnabled, u.CountdownItemsJson);

    public async Task<List<UserDto>> GetAllAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users
            .OrderBy(u => u.Username)
            .Select(u => new UserDto(u.Id, u.Username, u.DisplayName, u.Email, u.Role, u.CreatedAt, u.LastLoginAt, u.MustChangePassword, u.CountdownEnabled, u.CountdownItemsJson))
            .ToListAsync();
    }

    public async Task<List<UserLookupDto>> GetLookupAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users
            .Where(u => u.Role != "Administrator")
            .OrderBy(u => u.DisplayName)
            .Select(u => new UserLookupDto(u.Id, u.Username, u.DisplayName))
            .ToListAsync();
    }

    // First run: creates the very first user as administrator and seeds the default categories.
    // The caller has already verified the setup code. "No user exists yet" and the insert run in
    // one serializable transaction, so two concurrent setup requests cannot create two admins.
    public async Task<(ApplicationUser? User, AppError? Error)> CreateInitialAdminAsync(string username, string password, string displayName)
    {
        if (FieldRules.ValidateUsername(username) is { } nameError)
            return (null, new AppError(ErrorCodes.UsernameInvalid, nameError));
        var pwError = await appSettings.ValidatePasswordAsync(password);
        if (pwError is not null) return (null, new AppError(ErrorCodes.PasswordPolicy, pwError));

        return await DbConcurrency.RunSerializableAsync<(ApplicationUser?, AppError?)>(factory, async db =>
        {
            if (await db.Users.AnyAsync())
                return (null, new AppError(ErrorCodes.SetupAlreadyDone, "Die Ersteinrichtung ist bereits abgeschlossen. Bitte melde dich an.", StatusCodes.Status409Conflict));

            var user = new ApplicationUser
            {
                Username           = username.Trim(),
                NormalizedUsername = FieldRules.NormalizeUsername(username),
                PasswordHash       = BCrypt.Net.BCrypt.HashPassword(password),
                DisplayName        = string.IsNullOrWhiteSpace(displayName) ? username.Trim() : displayName.Trim(),
                Email              = "",
                Role               = "Administrator",
                CreatedAt          = DateTime.UtcNow,
                // A first installation opens no "What's new": start from the running version.
                WhatsNewSeenVersion = version.IsDev ? null : version.EntryVersion,
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();

            await DatabaseSeeder.SeedDefaultCategoriesAsync(db, user.Id);
            // Program.cs runs Ensure*Async at startup; repeated here because this user only comes
            // into existence at runtime, not at the next restart.
            await DatabaseSeeder.EnsurePaymentMethodsAsync(db, user.Id);
            await DatabaseSeeder.EnsureLendersAsync(db, user.Id);
            return (user, null);
        });
    }

    public async Task<(UserDto? User, AppError? Error)> CreateAsync(CreateUserRequest req)
    {
        if (FieldRules.ValidateUsername(req.Username) is { } nameError)
            return (null, new AppError(ErrorCodes.UsernameInvalid, nameError));
        var pwError = await appSettings.ValidatePasswordAsync(req.Password);
        if (pwError is not null) return (null, new AppError(ErrorCodes.PasswordPolicy, pwError));
        if (!ValidRoles.Contains(req.Role))
            return (null, new AppError(ErrorCodes.RoleInvalid, $"Ungültige Rolle „{req.Role}“. Erlaubt: {string.Join(", ", ValidRoles)}."));

        await using var db = await factory.CreateDbContextAsync();
        var normalized = FieldRules.NormalizeUsername(req.Username);
        if (await db.Users.AnyAsync(u => u.NormalizedUsername == normalized || u.Username == req.Username.Trim()))
            return (null, UsernameTaken());

        var user = new ApplicationUser
        {
            Username            = req.Username.Trim(),
            NormalizedUsername  = normalized,
            PasswordHash        = BCrypt.Net.BCrypt.HashPassword(req.Password),
            DisplayName         = req.DisplayName.Trim(),
            Email               = req.Email?.Trim() ?? "",
            Role                = req.Role,
            CreatedAt           = DateTime.UtcNow,
            WhatsNewSeenVersion = version.IsDev ? null : version.EntryVersion,
            MustChangePassword  = req.MustChangePassword,
        };
        // The user and their defaults are one transaction: a failure while seeding leaves no
        // account without defaults behind (the disposed transaction rolls back).
        await using var tx = await db.Database.BeginTransactionAsync();
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (DbConcurrency.IsUniqueViolation(ex))
        {
            // A concurrent request created the same name between the check and the insert.
            return (null, UsernameTaken());
        }

        // The account's own fallback category and the default payment methods and lenders exist
        // from the first sign-in, not only after the next server restart. Only this user is
        // seeded: other users may have emptied their lists on purpose.
        await DatabaseSeeder.EnsureUnbekanntCategoryAsync(db, user.Id);
        await DatabaseSeeder.EnsurePaymentMethodsAsync(db, user.Id);
        await DatabaseSeeder.EnsureLendersAsync(db, user.Id);
        await tx.CommitAsync();
        return (ToDto(user), null);
    }

    // The "at least one administrator" rule and the role change are one serializable
    // transaction: two admins demoting each other at the same moment cannot both succeed.
    // A role change ends all sessions of the affected user (bumped SessionVersion + revoked
    // refresh tokens), so the old role stops working on the next request.
    public async Task<(UserDto? User, AppError? Error)> UpdateAsync(int id, UpdateUserRequest req)
    {
        if (!ValidRoles.Contains(req.Role))
            return (null, new AppError(ErrorCodes.RoleInvalid, $"Ungültige Rolle „{req.Role}“. Erlaubt: {string.Join(", ", ValidRoles)}."));

        var (dto, error, roleChanged) = await DbConcurrency.RunSerializableAsync<(UserDto?, AppError?, bool)>(factory, async db =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return (null, null, false);

            var roleChanged = user.Role != req.Role;
            if (user.Role == "Administrator" && req.Role != "Administrator")
            {
                var adminCount = await db.Users.CountAsync(u => u.Role == "Administrator");
                if (adminCount <= 1)
                    return (null, new AppError(ErrorCodes.LastAdmin, "Mindestens ein Administrator muss verbleiben.", StatusCodes.Status409Conflict), false);
            }

            user.DisplayName        = req.DisplayName.Trim();
            user.Email              = req.Email?.Trim() ?? "";
            user.Role               = req.Role;
            user.MustChangePassword = req.MustChangePassword;
            user.CountdownEnabled   = req.CountdownEnabled;
            user.CountdownItemsJson = req.CountdownItemsJson;
            if (roleChanged) user.SessionVersion++;
            await db.SaveChangesAsync();
            return (ToDto(user), null, roleChanged);
        });

        if (dto is not null)
        {
            if (roleChanged)
            {
                await refreshTokens.RevokeAllForUserAsync(id);
                stepUp.RevokeAllFor(id);
            }
            securityCache.Invalidate(id);
        }
        return (dto, error);
    }

    // Account recovery: the admin knows the new password, so the user must choose their own on
    // next login, and every existing session of that account ends. All passkeys and security keys
    // of the account are removed as well: whoever took the account over may have registered one,
    // and a discoverable passkey would otherwise keep signing in without the password. Returns the
    // number of removed WebAuthn credentials. (The own password change in ProfileController keeps
    // them: there the owner proved the current password.)
    public async Task<(AppError? Error, int RemovedCredentials)> ResetPasswordAsync(int id, string newPassword)
    {
        var pwError = await appSettings.ValidatePasswordAsync(newPassword);
        if (pwError is not null) return (new AppError(ErrorCodes.PasswordPolicy, pwError), 0);

        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(id);
        if (user is null) return (new AppError(ErrorCodes.NotFound, $"Benutzer mit der Id {id} nicht gefunden.", StatusCodes.Status404NotFound), 0);

        user.PasswordHash       = BCrypt.Net.BCrypt.HashPassword(newPassword);
        user.MustChangePassword = true;
        user.SessionVersion++;
        await db.SaveChangesAsync();
        var removed = await db.WebAuthnCredentials.Where(c => c.UserId == id).ExecuteDeleteAsync();
        await refreshTokens.RevokeAllForUserAsync(id);
        stepUp.RevokeAllFor(id);
        securityCache.Invalidate(id);
        return (null, removed);
    }

    public async Task<(bool Found, AppError? Error)> DeleteAsync(int id, int requesterId)
    {
        if (id == requesterId)
            return (true, new AppError(ErrorCodes.SelfDelete, "Du kannst dein eigenes Konto nicht löschen.", StatusCodes.Status409Conflict));

        var result = await DbConcurrency.RunSerializableAsync<(bool, AppError?)>(factory, async db =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return (false, null);

            if (user.Role == "Administrator")
            {
                var adminCount = await db.Users.CountAsync(u => u.Role == "Administrator");
                if (adminCount <= 1)
                    return (true, new AppError(ErrorCodes.LastAdmin, "Der letzte Administrator kann nicht gelöscht werden.", StatusCodes.Status409Conflict));
            }

            // Explicit instead of relying on DB cascades: budgets and recurring rules first, then
            // the hub tables (Account/Category/Debt/Goal/Lender), each reachable from the user on
            // two paths (see AppDbContext). Everything else hangs off the user via cascade.
            db.Budgets.RemoveRange(db.Budgets.Where(b => b.UserId == id));
            db.RecurringTransactions.RemoveRange(db.RecurringTransactions.Where(r => r.UserId == id));
            await db.SaveChangesAsync();

            db.Accounts.RemoveRange(db.Accounts.Where(a => a.UserId == id));
            db.Categories.RemoveRange(db.Categories.Where(c => c.UserId == id));
            db.Debts.RemoveRange(db.Debts.Where(d => d.UserId == id));
            db.Goals.RemoveRange(db.Goals.Where(g => g.UserId == id));
            db.Lenders.RemoveRange(db.Lenders.Where(l => l.UserId == id));
            await db.SaveChangesAsync();

            db.Users.Remove(user);
            await db.SaveChangesAsync();
            return (true, null);
        });

        stepUp.RevokeAllFor(id);
        securityCache.Invalidate(id);
        return result;
    }

    public async Task<UserDto?> GetByIdAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var u = await db.Users.FindAsync(id);
        return u is null ? null : ToDto(u);
    }
}
