namespace Klarix.Api.Data.Models;

// A BankConnection is ONE bank login (bank code (BLZ) + credentials) for EXACTLY ONE Klarix account. Two
// accounts at the same bank (e.g. current account + savings account) mean two independent BankConnection rows
// with the same credentials but different IBANs. The account assignment itself still lives in
// BankConnectionAccount (the Accounts list practically always has exactly 1 entry). The data model
// technically still allows 1:n, so that no table migration is needed, but the application enforces
// 1:1 (see BankConnectionsController.Create). Reason: libfintx' HIUPD segment parsing
// (UPD.ParseAccounts) returns broken values for some bank accounts (DKB joint accounts confirmed),
// which make the transaction retrieval fail with 9160/9210. When the IBAN is typed in directly by
// the user (instead of the account list automatically queried from the bank), this parsing is
// skipped entirely, see BankSyncService.SyncAsync (ConnectionDetails instead of client.activeAccount).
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
