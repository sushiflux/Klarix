using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data;

public static class DatabaseSeeder
{
    private static readonly string[] DefaultPaymentMethods =
    [
        "Überweisung", "Lastschrift", "PayPal", "Kreditkarte",
        "Klarna", "Sofortüberweisung", "Apple Pay", "Google Pay", "Bargeld",
    ];

    private static readonly string[] DefaultLenders =
    [
        "IKANO Bank", "Targo Bank", "Santander", "Deutsche Bank",
        "Commerzbank", "DKB", "ING", "Volksbank", "Sparkasse", "Sonstige",
    ];

    // Startup only: every user without payment methods gets the defaults. Runtime code that creates
    // a user must use the per-user overload below; this one would also give the defaults back to
    // users who deleted them on purpose, and it fails for a user deleted between read and insert.
    public static async Task EnsurePaymentMethodsAsync(AppDbContext db)
    {
        var userIds = await db.Users.Select(u => u.Id).ToListAsync();
        foreach (var uid in userIds)
        {
            if (await db.PaymentMethods.AnyAsync(p => p.UserId == uid)) continue;
            db.PaymentMethods.AddRange(DefaultPaymentMethods.Select(n => new PaymentMethod { UserId = uid, Name = n }));
        }
        await db.SaveChangesAsync();
    }

    // Seeds the defaults for this one user, if they have no payment methods yet.
    public static async Task EnsurePaymentMethodsAsync(AppDbContext db, int userId)
    {
        if (await db.PaymentMethods.AnyAsync(p => p.UserId == userId)) return;
        db.PaymentMethods.AddRange(DefaultPaymentMethods.Select(n => new PaymentMethod { UserId = userId, Name = n }));
        await db.SaveChangesAsync();
    }

    // Startup only, see EnsurePaymentMethodsAsync(db).
    public static async Task EnsureLendersAsync(AppDbContext db)
    {
        var userIds = await db.Users.Select(u => u.Id).ToListAsync();
        foreach (var uid in userIds)
        {
            if (await db.Lenders.AnyAsync(l => l.UserId == uid)) continue;
            db.Lenders.AddRange(DefaultLenders.Select(n => new Lender { UserId = uid, Name = n }));
        }
        await db.SaveChangesAsync();
    }

    // Seeds the defaults for this one user, if they have no lenders yet.
    public static async Task EnsureLendersAsync(AppDbContext db, int userId)
    {
        if (await db.Lenders.AnyAsync(l => l.UserId == userId)) return;
        db.Lenders.AddRange(DefaultLenders.Select(n => new Lender { UserId = userId, Name = n }));
        await db.SaveChangesAsync();
    }

    public const string UnbekanntCategoryName = "Keine Kategorie";

    // Every user owns their "Keine Kategorie" fallback. Earlier versions kept a single one on the
    // first administrator's account and used it for everybody, which tied every user's data to
    // that account (it broke when the administrator changed or was deleted). This creates the
    // missing per-user categories and moves each user's references from the shared one to their own.
    // Idempotent: after the first run there is nothing left to move.
    public static async Task EnsureUnbekanntCategoryAsync(AppDbContext db)
    {
        var userIds = await db.Users.Select(u => u.Id).ToListAsync();
        foreach (var uid in userIds)
            await EnsureUnbekanntCategoryAsync(db, uid);
    }

    public static async Task<int> EnsureUnbekanntCategoryAsync(AppDbContext db, int userId)
    {
        var ownId = await db.Categories
            .Where(c => c.UserId == userId && c.Name == UnbekanntCategoryName)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync();
        if (ownId is null)
        {
            var created = new Category
            {
                UserId    = userId,
                Name      = UnbekanntCategoryName,
                Color     = "#9ca3af",
                Icon      = "help",
                IsDefault = true,
            };
            db.Categories.Add(created);
            await db.SaveChangesAsync();
            ownId = created.Id;
        }

        // References to another account's "Keine Kategorie" (the former shared one).
        var foreign = await db.Categories
            .Where(c => c.UserId != userId && c.Name == UnbekanntCategoryName)
            .Select(c => c.Id)
            .ToListAsync();
        if (foreign.Count > 0)
        {
            var own = ownId.Value;
            await db.Transactions.Where(t => t.UserId == userId && t.CategoryId != null && foreign.Contains(t.CategoryId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.CategoryId, (int?)own));
            await db.CategoryRules.Where(r => r.UserId == userId && r.CategoryId != null && foreign.Contains(r.CategoryId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.CategoryId, (int?)own));
            await db.RecurringTransactions.Where(r => r.UserId == userId && r.CategoryId != null && foreign.Contains(r.CategoryId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.CategoryId, (int?)own));
        }
        return ownId.Value;
    }

    // Id of the user's own fallback category, or null when it does not exist (yet).
    public static Task<int?> FindUnbekanntCategoryIdAsync(AppDbContext db, int userId) =>
        db.Categories
            .Where(c => c.UserId == userId && c.Name == UnbekanntCategoryName)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync();

    // Wird nach der Ersteinrichtung (AuthController/POST api/auth/setup) für den frisch
    // angelegten Administrator aufgerufen — ersetzt das frühere automatische admin/admin,
    // das beim allerersten Start ungefragt angelegt wurde.
    public static async Task SeedDefaultCategoriesAsync(AppDbContext db, int userId)
    {
        var categories = new List<Category>
        {
            new() { UserId = userId, Name = "Gehalt",        Color = "#16a34a", Icon = "payments",            IsDefault = true  },
            new() { UserId = userId, Name = "Freelance",     Color = "#0d9488", Icon = "work",                IsDefault = false },
            new() { UserId = userId, Name = "Lebensmittel",  Color = "#ea580c", Icon = "shopping_cart",       IsDefault = true  },
            new() { UserId = userId, Name = "Wohnen",        Color = "#7c3aed", Icon = "home",                IsDefault = true  },
            new() { UserId = userId, Name = "Transport",     Color = "#2563eb", Icon = "directions_car",      IsDefault = true  },
            new() { UserId = userId, Name = "Restaurant",    Color = "#db2777", Icon = "restaurant",          IsDefault = true  },
            new() { UserId = userId, Name = "Unterhaltung",  Color = "#d97706", Icon = "movie",               IsDefault = true  },
            new() { UserId = userId, Name = "Gesundheit",    Color = "#dc2626", Icon = "local_hospital",      IsDefault = true  },
            new() { UserId = userId, Name = "Sonstiges",     Color = "#6b7280", Icon = "more_horiz",          IsDefault = true  },
            new() { UserId = userId, Name = "Keine Kategorie", Color = "#9ca3af", Icon = "help",              IsDefault = true  },
        };
        db.Categories.AddRange(categories);
        await db.SaveChangesAsync();
    }

    // Führt BankConnection-Zeilen desselben Nutzers zusammen, wenn sie zur selben Bank (BLZ) mit
    // identischem Login gehören — z.B. wenn früher pro Klarix-Konto (Einzelkonto,
    // Gemeinschaftskonto) eine eigene, separate Verbindung angelegt wurde, obwohl derselbe
    // FinTS-Login beide Konten bedient. Läuft nach jeder Migration (Program.cs), ist aber ab dem
    // ersten erfolgreichen Durchlauf ein No-op.
    //
    // EncryptionService.Encrypt() verwendet einen zufälligen IV pro Aufruf (verifiziert am
    // tatsächlichen Code) — ein reiner Byte-Vergleich der EncryptedUsername-Spalten kann zwei
    // Verbindungen mit identischem Klartext-Login deshalb NICHT erkennen. Daher wird hier
    // entschlüsselt, statt (wie ursprünglich angenommen) rein per SQL in der EF-Migration zu
    // vergleichen.
    //
    // Tolerant per row: a login that cannot be decrypted (Encryption:Key replaced without the
    // right Encryption:PreviousKey) must not stop the start. Such a row is left out of the merge
    // and only reported with its id (never the value); its sync then answers
    // bank.credentials_unreadable and the user re-enters the login.
    public static async Task MergeDuplicateBankConnectionsAsync(AppDbContext db, EncryptionService encryption, ILogger logger)
    {
        var connections = await db.BankConnections
            .Include(bc => bc.Accounts)
            .ToListAsync();

        var readable = new List<(BankConnection Connection, string Username)>();
        foreach (var bc in connections)
        {
            try
            {
                readable.Add((bc, encryption.Decrypt(bc.EncryptedUsername)));
            }
            catch (Exception ex)
            {
                // Only the id and the exception type: neither the value nor the exception text.
                logger.LogWarning("Bank-Login der Bankverbindung {ConnectionId} lässt sich nicht entschlüsseln ({Reason}; Encryption:Key bzw. Encryption:PreviousKey prüfen). Die Verbindung wird beim Zusammenführen übersprungen.", bc.Id, ex.GetType().Name);
            }
        }

        var groups = readable
            .GroupBy(x => (x.Connection.UserId, x.Connection.BlzCode, x.Username), x => x.Connection);

        foreach (var group in groups)
        {
            var ordered = group.OrderBy(bc => bc.Id).ToList();
            if (ordered.Count < 2) continue;

            var keep = ordered[0];
            foreach (var dup in ordered.Skip(1))
            {
                foreach (var bca in dup.Accounts)
                    bca.BankConnectionId = keep.Id;
                db.BankConnections.Remove(dup);
            }
        }

        await db.SaveChangesAsync();
    }
    // Rewrites credentials still stored in the legacy unauthenticated AES-CBC format (or written
    // with Encryption:PreviousKey after a key rotation) to AES-GCM under the current key
    // (see EncryptionService). Idempotent: rows already in v1 format are skipped, so after the
    // first run this is a cheap no-op. Each value is decrypted, re-encrypted and verified by a
    // round trip before it replaces the old one; a value that cannot be decrypted (e.g. it was
    // written with a different Encryption:Key) is left untouched and only reported, never lost.
    // Consequence: once rewritten, versions before this change can no longer read these values.
    public static async Task ReencryptLegacySecretsAsync(AppDbContext db, EncryptionService encryption, ILogger logger)
    {
        string? Upgrade(string? value, string what, int id)
        {
            if (value is null) return null;
            try
            {
                // Inside the try: a malformed value (e.g. not Base64) must not stop the start either.
                if (!encryption.NeedsUpgrade(value)) return null;
                var plain = encryption.Decrypt(value);
                var upgraded = encryption.Encrypt(plain);
                return encryption.Decrypt(upgraded) == plain ? upgraded : null;
            }
            catch (Exception ex)
            {
                // Only the exception type: the value itself never goes to the log.
                logger.LogWarning("Verschlüsselter Wert ({What}, Id {Id}) ließ sich nicht entschlüsseln ({Reason}) und bleibt unverändert.", what, id, ex.GetType().Name);
                return null;
            }
        }

        var changed = 0;
        foreach (var bc in await db.BankConnections.ToListAsync())
        {
            if (Upgrade(bc.EncryptedUsername, "Bank-Login", bc.Id) is { } u) { bc.EncryptedUsername = u; changed++; }
            if (Upgrade(bc.EncryptedPin, "Bank-PIN", bc.Id) is { } p) { bc.EncryptedPin = p; changed++; }
        }
        foreach (var user in await db.Users.Where(x => x.TwoFactorSecret != null || x.TwoFactorPendingSecret != null).ToListAsync())
        {
            if (Upgrade(user.TwoFactorSecret, "TOTP-Secret", user.Id) is { } t) { user.TwoFactorSecret = t; changed++; }
            if (Upgrade(user.TwoFactorPendingSecret, "TOTP-Secret (Einrichtung)", user.Id) is { } pt) { user.TwoFactorPendingSecret = pt; changed++; }
        }

        if (changed == 0) return;
        await db.SaveChangesAsync();
        logger.LogWarning("{Count} gespeicherte Zugangsdaten auf AES-GCM mit dem aktuellen Schlüssel umgeschlüsselt.", changed);
    }

    // Recomputes NormalizedUsername with the rule of the code (FieldRules.NormalizeUsername:
    // Trim + ToUpperInvariant). The migration that introduced the column filled it with SQL
    // UPPER(TRIM()), which depends on the database collation: under a C/POSIX collation it leaves
    // umlauts as they are ("müller" -> "MüLLER"), so "Müller" created later would not collide.
    // Names that collide under the code rule keep a "#<id>" suffix on the later account, exactly
    // like the migration did, and keep signing in with their exact name (AuthService). Cheap no-op
    // once everything agrees.
    public static async Task NormalizeUsernamesAsync(AppDbContext db, ILogger logger)
    {
        var users = await db.Users.OrderBy(u => u.Id).ToListAsync();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var wanted = new Dictionary<int, string>();
        foreach (var u in users)
        {
            var normalized = Klarix.Api.Security.FieldRules.NormalizeUsername(u.Username);
            var value = taken.Add(normalized) ? normalized : normalized + "#" + u.Id;
            taken.Add(value);
            wanted[u.Id] = value;
        }

        var changing = users.Where(u => u.NormalizedUsername != wanted[u.Id]).ToList();
        if (changing.Count == 0) return;

        // Two steps inside one transaction, so swapping values between rows never trips the
        // unique index halfway through.
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var u in changing) u.NormalizedUsername = "#tmp#" + u.Id;
        await db.SaveChangesAsync();
        foreach (var u in changing) u.NormalizedUsername = wanted[u.Id];
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        logger.LogInformation("Normalisierte Benutzernamen von {Count} Konto/Konten an die Regel des Codes angeglichen.", changing.Count);
    }
}
