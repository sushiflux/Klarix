namespace Klarix.Api.Data.Models;

// The bank connection assigned to a Klarix account (BankAccountNumber/Iban/Bic/SubAccount come
// directly from the user when it is created, see BankConnectionsController.Create — no discovery
// query to the bank anymore, see the BankConnection comment). It also carries the sync state
// (LastSync/SyncStatus/LastBankBalance/...).
public class BankConnectionAccount
{
    public int  Id               { get; set; }
    public int  BankConnectionId { get; set; }
    public int? AccountId        { get; set; }

    public string  BankAccountNumber { get; set; } = "";
    public string? Iban              { get; set; }
    public string? Bic               { get; set; }
    public int?    SubAccount        { get; set; }

    public DateTime?      LastSync         { get; set; }
    public BankSyncStatus SyncStatus       { get; set; } = BankSyncStatus.Never;
    // The failure text in German, as always, and the same text in English (null for failures stored
    // before the English text existed): the connection list returns the one of the request's language.
    public string?        LastError        { get; set; }
    public string?        LastErrorEn      { get; set; }
    // Stable API error code (bank.*) belonging to LastError, so the UI can show the right headline
    // for an old failure. Null after a successful sync and for failures stored before it existed.
    [System.ComponentModel.DataAnnotations.MaxLength(64)]
    public string?        LastErrorCode    { get; set; }
    public decimal?       LastBankBalance  { get; set; }

    // Signierter Netto-Betrag ALLER von der Bank als MT942-"Pending" gemeldeten Positionen dieses
    // Kontos (vorgemerkt + anstehend zusammen) — fließt unverändert in die Saldo-Anzeige ein, siehe
    // Dashboard.tsx's displayCurrentBalance. LastUpcomingAmount schlüsselt davon separat den Anteil
    // der SEPA-Lastschriften auf (z.B. eine bereits angekündigte, aber noch nicht fällige
    // Versicherungsabbuchung) — rein informativ für die Anzeige, nicht Teil einer eigenen
    // Summenberechnung.
    public decimal?       LastPendingAmount { get; set; }

    // Anteil von LastPendingAmount, der zu SEPA-Lastschriften gehört (erkannt an Mandatsreferenz +
    // Gläubiger-ID, siehe BankSyncService.SyncOneAccountAsync) statt zu bereits erfolgten
    // Kartenzahlungen — an echten Vergleichsbuchungen verifiziert, NICHT am Buchungsdatum
    // festgemacht (eine Kartenzahlung kann ebenfalls ein zukünftiges Wertstellungsdatum haben, gilt
    // trotzdem als "vorgemerkt", nicht "anstehend"). Bleibt null, wenn der Saldo über den
    // HKSAL-Fallback (MarkedTransactions) statt aus echten MT942-Einzelpositionen kam — der liefert
    // nur einen Netto-Wert ohne SEPA-Referenzfelder, eine Aufteilung ist dort nicht möglich
    // (betrifft nur brandneue Konten ohne Umsätze im Abrufzeitraum).
    public decimal?       LastUpcomingAmount { get; set; }

    public int            LastImportedCount { get; set; }
    public bool           IsActive          { get; set; } = true;
    public DateTime       CreatedAt         { get; set; } = DateTime.UtcNow;

    public BankConnection BankConnection { get; set; } = null!;
    public Account?       Account        { get; set; }
}
