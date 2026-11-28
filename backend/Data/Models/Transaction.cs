using System.Text.Json.Serialization;
namespace Klarix.Api.Data.Models;

public class Transaction
{
    public int             Id          { get; set; }
    public int             UserId      { get; set; }
    public decimal         Amount      { get; set; }
    public string          Description { get; set; } = "";
    public DateTime        Date        { get; set; } = DateTime.Today;
    public int?            CategoryId  { get; set; }
    public TransactionType Type        { get; set; }
    public string          Notes       { get; set; } = "";

    public int?    AccountId { get; set; }
    public int?    DebtId    { get; set; }

    // true für Transaktionen, die per Bank-Sync (FinTS) importiert wurden — die dürfen
    // nur noch in der Kategorie geändert werden und nicht gelöscht werden (siehe
    // TransactionService.UpdateAsync/DeleteAsync), damit sie den echten Bankdaten treu bleiben.
    public bool    IsBankSynced { get; set; } = false;

    // true für vorgemerkte (noch nicht gebuchte) Umsätze aus dem CAMT.052-Bericht (siehe
    // BankSyncService). Wird bei jedem Sync komplett neu geschrieben (alte Zeilen gelöscht,
    // aktuell gemeldete neu eingefügt) — sobald ein vorgemerkter Umsatz gebucht wird, taucht er
    // stattdessen als normale (IsPending=false) Transaktion aus dem MT940-Kontoauszug auf.
    public bool    IsPending    { get; set; } = false;

    // SEPA-Referenzfelder aus dem MT940/MT942-Kontoauszug (libfintx.Swift.SwiftTransaction) —
    // nicht jede Bank/Buchung füllt alle davon, daher alle nullable. Werden von BankSyncService
    // beim Sync übernommen und dienen als robusteres Match-Signal zwischen einer
    // RecurringTransaction-Regel und der tatsächlichen Bank-Buchung (siehe
    // TransactionMatching.MatchesRecurring) — stärker als der bisherige reine Betrag+Text-Abgleich,
    // da z.B. die Mandatsreferenz einer Lastschrift über Monate hinweg stabil bleibt, auch wenn
    // der abgebuchte Betrag schwankt (variable Nebenkosten o.ä.).
    public string? RecipientIban     { get; set; }  // IBAN
    public string? RecipientBic      { get; set; }  // BIC
    public string? MandateReference  { get; set; }  // MREF
    public string? CreditorId        { get; set; }  // CRED
    public string? EndToEndReference { get; set; }  // EREF
    public string? CustomerReference { get; set; }  // KREF bzw. swift.CustomerReference

    // Never bound from or written to JSON: a nested "user" object in a request body would

    // otherwise be inserted by EF as a new account (with role and password hash chosen by the caller).

    [JsonIgnore] public ApplicationUser? User     { get; set; }
    public Category?        Category { get; set; }
    public Account?         Account  { get; set; }
    public Debt?            Debt     { get; set; }
}
