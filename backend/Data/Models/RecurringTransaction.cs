namespace Klarix.Api.Data.Models;

public class RecurringTransaction
{
    public int     Id          { get; set; }
    public int     UserId      { get; set; }
    public string  Description { get; set; } = "";
    public decimal Amount      { get; set; }
    public string  Type        { get; set; } = "Expense"; // "Income" | "Expense"
    public int?    CategoryId  { get; set; }
    public int?    AccountId   { get; set; }
    public int?    DayOfMonth  { get; set; } // 1–31, aus dem Datum der Quelltransaktion
    public DateTime? EndDate   { get; set; } // optional — nach diesem Datum gilt sie als abgelaufen
    public bool    IsActive    { get; set; } = true;
    public DateTime CreatedAt  { get; set; } = DateTime.UtcNow;

    // Die Bank-Transaktion, aus der diese wiederkehrende Regel erstellt wurde (per Klick auf
    // "Als wiederkehrend markieren"/"Als Kredit hinzufügen" in Transactions.tsx). Wird von
    // DashboardService.GetRecurringForecastAsync genutzt, um diese eine Buchung explizit von der
    // Prognose auszuschließen — zuverlässiger als der Name+Betrag-Ähnlichkeits-Fallback, der bei
    // mehreren ähnlichen wiederkehrenden Positionen (z.B. zwei Abos mit ähnlichem Betrag)
    // fehlzuordnen könnte. Bleibt null bei älteren, vor dieser Änderung angelegten Regeln — dafür
    // greift weiterhin der Fuzzy-Check als Fallback.
    public int?    SourceTransactionId { get; set; }

    // Von SourceTransaction beim Erstellen der Regel kopiert (nicht live nachgeladen) — bleiben
    // also auch dann als Match-Signal nutzbar, wenn SourceTransactionId später auf null fällt
    // (z.B. weil die Quelltransaktion gelöscht wurde). Siehe Transaction.cs für Feld-Erklärung und
    // TransactionMatching.MatchesRecurring für die Priorisierung gegenüber dem Fuzzy-Fallback.
    public string? RecipientIban     { get; set; }
    public string? RecipientBic      { get; set; }
    public string? MandateReference  { get; set; }
    public string? CreditorId        { get; set; }
    public string? EndToEndReference { get; set; }
    public string? CustomerReference { get; set; }

    public ApplicationUser User     { get; set; } = null!;
    public Category?       Category { get; set; }
    public Account?        Account  { get; set; }
    public Transaction?    SourceTransaction { get; set; }
}
