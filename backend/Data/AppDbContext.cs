using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data;

public abstract class AppDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<ApplicationUser>     Users                 { get; set; }
    public DbSet<Account>             Accounts              { get; set; }
    public DbSet<Transaction>         Transactions          { get; set; }
    public DbSet<Category>            Categories            { get; set; }
    public DbSet<Budget>              Budgets               { get; set; }
    public DbSet<Goal>                 Goals                 { get; set; }
    public DbSet<Debt>                 Debts                 { get; set; }
    public DbSet<PaymentMethod>        PaymentMethods        { get; set; }
    public DbSet<Lender>               Lenders               { get; set; }
    public DbSet<Threshold>            Thresholds            { get; set; }
    public DbSet<SystemSetting>        SystemSettings        { get; set; }
    public DbSet<ActivityLog>          ActivityLogs          { get; set; }
    public DbSet<CategoryRule>         CategoryRules         { get; set; }
    public DbSet<BankConnection>           BankConnections           { get; set; }
    public DbSet<RefreshToken>             RefreshTokens             { get; set; }
    public DbSet<WebAuthnCredential>       WebAuthnCredentials       { get; set; }
    public DbSet<RecurringTransaction>     RecurringTransactions     { get; set; }
    public DbSet<DismissedRecurringSuggestion> DismissedRecurringSuggestions { get; set; }
    public DbSet<BankConnectionAccount>    BankConnectionAccounts    { get; set; }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Account/Category/Debt/Goal/Lender (and RecurringTransaction) are directly cascade-owned by
        // User and are themselves referenced (SetNull) by Transaction/RecurringTransaction/
        // BankConnection/CategoryRule/Budget, so each is reachable from User via two paths.
        // SQLite (and PostgreSQL before it) accept that. UserService.DeleteAsync still deletes them explicitly before
        // removing the user, so the order of the deletes never depends on the DB-level cascade.
        const DeleteBehavior userOwnedHubDelete = DeleteBehavior.Cascade;

        b.Entity<Account>()
            .HasOne(a => a.User)
            .WithMany(u => u.Accounts)
            .HasForeignKey(a => a.UserId)
            .OnDelete(userOwnedHubDelete);

        b.Entity<Category>()
            .HasOne(c => c.User)
            .WithMany(u => u.Categories)
            .HasForeignKey(c => c.UserId)
            .OnDelete(userOwnedHubDelete);

        // Self-referencing FK of the two-level category hierarchy (parent -> children). Restrict,
        // because CategoryService.DeleteAsync refuses to delete a category that still has
        // children; the FK is only the database-side backstop for the same invariant.
        b.Entity<Category>()
            .HasOne(c => c.ParentCategory)
            .WithMany(c => c.Children)
            .HasForeignKey(c => c.ParentCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        b.Entity<Debt>()
            .HasOne(d => d.User)
            .WithMany()
            .HasForeignKey(d => d.UserId)
            .OnDelete(userOwnedHubDelete);

        b.Entity<Goal>()
            .HasOne(g => g.User)
            .WithMany(u => u.Goals)
            .HasForeignKey(g => g.UserId)
            .OnDelete(userOwnedHubDelete);

        b.Entity<Lender>()
            .HasOne(l => l.User)
            .WithMany()
            .HasForeignKey(l => l.UserId)
            .OnDelete(userOwnedHubDelete);

        b.Entity<Transaction>()
            .HasOne(t => t.Account)
            .WithMany(a => a.Transactions)
            .HasForeignKey(t => t.AccountId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Entity<Transaction>()
            .HasOne(t => t.Category)
            .WithMany(c => c.Transactions)
            .HasForeignKey(t => t.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        // Deleting a category removes its budgets (CategoryService also deletes them explicitly).
        b.Entity<Budget>()
            .HasOne(bu => bu.Category)
            .WithMany(c => c.Budgets)
            .HasForeignKey(bu => bu.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<Transaction>()
            .HasOne(t => t.Debt)
            .WithMany()
            .HasForeignKey(t => t.DebtId)
            .OnDelete(DeleteBehavior.SetNull);

        // A goal or loan may belong to one account; deleting the account keeps it, just without account.
        b.Entity<Goal>()
            .HasOne<Account>()
            .WithMany()
            .HasForeignKey(g => g.AccountId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Entity<Debt>()
            .HasOne<Account>()
            .WithMany()
            .HasForeignKey(d => d.AccountId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Entity<Debt>()
            .HasOne(d => d.Lender)
            .WithMany()
            .HasForeignKey(d => d.LenderId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Entity<Transaction>().Property(t => t.Amount).HasPrecision(18, 2);
        b.Entity<Budget>().Property(bu => bu.PlannedAmount).HasPrecision(18, 2);

        // Lookup-Indizes für den SEPA-Referenz-Abgleich (TransactionMatching.MatchesRecurring) —
        // MandateReference/EndToEndReference werden pro Sync gegen alle Transaktionen des Monats
        // verglichen, ein Index hält das bei wachsender Transaktionszahl performant.
        b.Entity<Transaction>().HasIndex(t => t.MandateReference);
        b.Entity<Transaction>().HasIndex(t => t.EndToEndReference);

        // Zusammengesetzter Index für das mit Abstand häufigste Zugriffsmuster im ganzen Projekt:
        // "alle Transaktionen dieses Nutzers in einem Datumsbereich, absteigend sortiert" —
        // DashboardService (GetTotalBalanceAsync, GetCurrentMonthTotalsAsync,
        // GetYearToDateTotalsAsync, GetMonthTrendAsync, GetCategorySpendingAsync,
        // GetBudgetProgressAsync) und TransactionService (GetAllAsync,
        // GetByTypeAndRangeAsync) filtern/sortieren praktisch alle nach genau (UserId, Date). Der
        // bereits vorhandene IX_Transactions_UserId deckt nur die UserId-Gleichheit ab — die
        // Datumsbereichsfilterung und ORDER BY Date DESC brauchen danach immer noch einen
        // separaten Sortierschritt. Reihenfolge (UserId, Date) statt (Date, UserId), da UserId
        // immer als Gleichheitsfilter auftritt (bester erster Index-Schlüssel), Date als
        // Bereichsfilter/Sortierschlüssel danach.
        b.Entity<Transaction>().HasIndex(t => new { t.UserId, t.Date });

        b.Entity<Goal>().Property(g => g.TargetAmount).HasPrecision(18, 2);
        b.Entity<Goal>().Property(g => g.CurrentAmount).HasPrecision(18, 2);

        b.Entity<Debt>().Property(d => d.OriginalAmount).HasPrecision(18, 2);
        b.Entity<Debt>().Property(d => d.RemainingAmount).HasPrecision(18, 2);
        b.Entity<Debt>().Property(d => d.InterestRate).HasPrecision(6, 3);
        b.Entity<Debt>().Property(d => d.IntroInterestRate).HasPrecision(6, 3);
        b.Entity<Debt>().Property(d => d.MonthlyPayment).HasPrecision(18, 2);

        b.Entity<SystemSetting>().HasKey(s => s.Key);

        b.Entity<CategoryRule>()
            .HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<CategoryRule>()
            .HasOne(r => r.Category)
            .WithMany()
            .HasForeignKey(r => r.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Entity<CategoryRule>()
            .HasIndex(r => new { r.UserId, r.Pattern })
            .IsUnique();

        b.Entity<BankConnection>()
            .HasOne(bc => bc.User)
            .WithMany()
            .HasForeignKey(bc => bc.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Eine BankConnection (ein Bank-Login) kann mehrere Klarix-Konten bedienen — siehe
        // BankConnectionAccount für die Erklärung. Cascade auf BankConnection: löscht man die
        // Verbindung, verschwinden alle ihre Konto-Zuordnungen mit. AccountId bleibt SetNull wie
        // zuvor auf BankConnection selbst.
        b.Entity<BankConnectionAccount>()
            .HasOne(bca => bca.BankConnection)
            .WithMany(bc => bc.Accounts)
            .HasForeignKey(bca => bca.BankConnectionId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<BankConnectionAccount>()
            .HasOne(bca => bca.Account)
            .WithMany()
            .HasForeignKey(bca => bca.AccountId)
            .OnDelete(DeleteBehavior.SetNull);

        // Usernames are unique case-insensitively ("Admin" and "admin" must not coexist). The
        // normalized copy carries the unique index, so uniqueness does not depend on a
        // case-insensitive collation of the database.
        b.Entity<ApplicationUser>()
            .Property(u => u.NormalizedUsername)
            .HasMaxLength(256);

        b.Entity<ApplicationUser>()
            .HasIndex(u => u.NormalizedUsername)
            .IsUnique();

        // Leaf table: nothing references RefreshToken, it simply goes with its user.
        b.Entity<RefreshToken>()
            .HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<RefreshToken>()
            .HasIndex(r => r.TokenHash)
            .IsUnique();

        // Ebenfalls reine Blatt-Tabelle, gleiches Muster wie RefreshToken. Unique-Index auf
        // CredentialId: der passwortlose Login-Flow (Passkey) kennt den User zu Beginn nicht und
        // muss ihn ausschließlich über einen globalen CredentialId-Lookup auflösen.
        b.Entity<WebAuthnCredential>()
            .HasOne(w => w.User)
            .WithMany()
            .HasForeignKey(w => w.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<WebAuthnCredential>()
            .HasIndex(w => w.CredentialId)
            .IsUnique();

        // RecurringTransaction hangs off the user twice: directly (cascade) and through
        // SourceTransaction (Transaction -> RecurringTransaction, SetNull), and Transactions cascade
        // from the user as well; UserService.DeleteAsync removes the rules explicitly. Keeping
        // SetNull on the source FK means deleting a source transaction still clears the reference
        // on every delete path.
        b.Entity<RecurringTransaction>()
            .HasOne(rt => rt.User)
            .WithMany()
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(userOwnedHubDelete);

        b.Entity<RecurringTransaction>()
            .HasOne(rt => rt.Category)
            .WithMany()
            .HasForeignKey(rt => rt.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Entity<RecurringTransaction>()
            .HasOne(rt => rt.Account)
            .WithMany()
            .HasForeignKey(rt => rt.AccountId)
            .OnDelete(DeleteBehavior.SetNull);

        // Verweist auf die Bank-Transaktion, die diese Regel ausgelöst hat (siehe
        // RecurringTransaction.SourceTransactionId) — SetNull statt Cascade, damit das Löschen
        // der Quelltransaktion (z.B. bei einem erneuten Bank-Sync) nicht versehentlich die ganze
        // wiederkehrende Regel mit entfernt.
        b.Entity<RecurringTransaction>()
            .HasOne(rt => rt.SourceTransaction)
            .WithMany()
            .HasForeignKey(rt => rt.SourceTransactionId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Entity<RecurringTransaction>()
            .Property(rt => rt.Amount)
            .HasPrecision(18, 2);

        // Ebenfalls reine Blatttabelle, gleiches Muster wie RecurringTransaction oben.
        b.Entity<DismissedRecurringSuggestion>()
            .HasOne(d => d.User)
            .WithMany()
            .HasForeignKey(d => d.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<DismissedRecurringSuggestion>()
            .Property(d => d.Amount)
            .HasPrecision(18, 2);

        b.Entity<DismissedRecurringSuggestion>()
            .HasIndex(d => new { d.UserId, d.Pattern, d.Amount });

        // Audit trail: the log is paged newest first, so OccurredAt is indexed. Target/detail/ip
        // are optional; sizes mirror the limits LogAsync applies.
        b.Entity<ActivityLog>().Property(l => l.TargetName).HasMaxLength(ActivityLog.MaxName);
        b.Entity<ActivityLog>().Property(l => l.Detail).HasMaxLength(ActivityLog.MaxDetail);
        b.Entity<ActivityLog>().Property(l => l.IpAddress).HasMaxLength(ActivityLog.MaxIp);
        b.Entity<ActivityLog>().HasIndex(l => l.OccurredAt);

        // Last changelog version this user has seen in "What's new" (see WhatsNewService).
        b.Entity<ApplicationUser>().Property(u => u.WhatsNewSeenVersion).HasMaxLength(40);

        // Provider-specific column types (jsonb of the frozen PostgreSQL history) live in the provider's own context, so this
        // shared model names no provider. Under SQLite both JSON columns are TEXT.
    }

    // The audit trail is append-only: rows may be added, never changed or removed through the
    // application. (Bulk statements and the database itself are not covered by this guard; it
    // keeps every code path of the app honest.)
    private void GuardAppendOnlyLog()
    {
        if (ChangeTracker.Entries<ActivityLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Das Aktivitätslog ist nur anhängend: Einträge werden weder geändert noch gelöscht.");
    }

    // PostgreSQL numeric(p,s) rounded every amount to s places on write (half away from zero) and refused numbers that do not
    // fit. SQLite stores a decimal as text and does neither, so the app does it before every write, for every decimal property
    // with a configured scale. Not a value converter: a converter would also round query parameters (e.g. the bounds of the
    // 2 % tolerance) and change results. Properties without a precision (balances reported by the bank) stay exact, like
    // numeric without (p,s). ExecuteUpdate bypasses this; a bulk update that writes amounts must round them itself.
    private void NormalizeDecimals()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var property in entry.Properties)
            {
                var meta = property.Metadata;
                if (meta.ClrType != typeof(decimal) && meta.ClrType != typeof(decimal?)) continue;
                if (meta.GetScale() is not int scale || property.CurrentValue is not decimal value) continue;

                var rounded = decimal.Round(value, scale, MidpointRounding.AwayFromZero);
                if (meta.GetPrecision() is int precision && !FitsIntegerDigits(rounded, precision - scale))
                    throw new DbUpdateException(
                        $"Betrag außerhalb des Bereichs numeric({precision},{scale}): {entry.Metadata.ClrType.Name}.{meta.Name}");
                if (rounded != value) property.CurrentValue = rounded;
            }
        }
    }

    // True when |value| < 10^digits, i.e. the value has at most that many digits before the decimal point.
    private static bool FitsIntegerDigits(decimal value, int digits)
    {
        if (digits >= 28) return true;   // every decimal fits
        var limit = 1m;
        for (var i = 0; i < digits; i++) limit *= 10m;
        return Math.Abs(value) < limit;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        NormalizeDecimals();
        GuardAppendOnlyLog();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        NormalizeDecimals();
        GuardAppendOnlyLog();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}
