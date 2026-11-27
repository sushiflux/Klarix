namespace Fluxo.Api.Data.Models;

// Eine BankConnection ist EIN Bank-Zugang (BLZ + Zugangsdaten) für GENAU EIN Fluxo-Konto — zwei
// Konten bei derselben Bank (z.B. Giro + Tagesgeld) bedeuten zwei unabhängige BankConnection-Zeilen
// mit denselben Zugangsdaten, aber unterschiedlicher IBAN. Die Konto-Zuordnung selbst lebt weiterhin
// in BankConnectionAccount (Accounts-Liste hat praktisch immer genau 1 Eintrag) — das Datenmodell
// erlaubt technisch weiterhin 1:n, um keine Tabellen-Migration zu brauchen, aber die Anwendung
// erzwingt 1:1 (siehe BankConnectionsController.Create). Grund: libfintx' HIUPD-Segment-Parsing
// (UPD.ParseAccounts) liefert für manche Bank-Konten (DKB-Gemeinschaftskonten bestätigt) kaputte
// Werte, die den Transaktionsabruf mit 9160/9210 scheitern lassen — mit direkt vom Nutzer
// eingetippter IBAN (statt automatisch bei der Bank abgefragter Kontenliste) entfällt dieses
// Parsing komplett, siehe BankSyncService.SyncAsync (ConnectionDetails statt client.activeAccount).
public class BankConnection
{
    public int    Id       { get; set; }
    public int    UserId   { get; set; }
    public string BankName { get; set; } = "";
    public int    BlzCode  { get; set; }
    public string FinTsUrl { get; set; } = "";
    public string EncryptedUsername { get; set; } = "";
    public string EncryptedPin      { get; set; } = "";
    public DateTime       CreatedAt  { get; set; } = DateTime.UtcNow;

    // Sent by the frontend on creation (BankSearchInput knows the BIC from COMMON_BANKS or the form
    // field). Some banks do not return their own BIC over FinTS, so this is the fallback in
    // BankSyncService.SyncAsync. Nullable because connections created before this field existed
    // have no value.
    public string? Bic { get; set; }

    public ApplicationUser? User     { get; set; }
    public List<BankConnectionAccount> Accounts { get; set; } = [];
}
