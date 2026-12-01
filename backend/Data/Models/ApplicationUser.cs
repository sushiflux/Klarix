using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Klarix.Api.Data.Models;

public class ApplicationUser
{
    public int    Id           { get; set; }
    public string Username     { get; set; } = "";
    // Upper-invariant copy of Username for the case-insensitive unique index and login lookup.
    // Set together with Username (FieldRules.NormalizeUsername), never edited on its own.
    public string NormalizedUsername { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string DisplayName  { get; set; } = "";
    public string Email        { get; set; } = "";
    public string Role              { get; set; } = "Benutzer";
    public bool   PlayDashboardAnimations { get; set; } = true;
    public string? DashboardLayoutJson { get; set; }

    // Icon-Packs — bestimmt, mit welcher Icon-Bibliothek Kategorie-/Zahlungsart-/Kreditgeber-/
    // Sparziel-Icons app-weit gerendert werden ("material", "material-symbols", "lucide",
    // "phosphor", "fa-solid"). Gespeicherte Icon-Namen (Category.Icon usw.) bleiben davon
    // unberührt — sie sind immer Material-Icon-Namen; die Übersetzung ins gewählte Pack passiert
    // rein beim Rendern im Frontend (siehe frontend/src/utils/resolveIcon.ts). Ein unbekannter
    // Wert führt am Frontend nur zum generischen Fallback-Icon, kein Absturz — daher kein Enum.
    [MaxLength(20)]
    public string IconPack { get; set; } = "material";
    public DateTime  CreatedAt           { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt         { get; set; }
    public bool      MustChangePassword  { get; set; } = false;

    // Bumped on password change, admin password reset, role change and admin 2FA reset. The
    // access token carries the value it was issued with (claim "sv"); a mismatch rejects the
    // token on the next request (see UserSecurityCache), so those changes end other sessions
    // immediately instead of after the token lifetime.
    public int       SessionVersion      { get; set; } = 0;

    // Last changelog version shown to this user in "What's new" (as written in the changelog
    // heading, e.g. "v2026.11.12"). The lower bound for the next window. A new account stores
    // the running version, so a first installation opens nothing; null = account from before
    // this feature existed.
    public string?   WhatsNewSeenVersion { get; set; }

    // When the default payment methods and lenders were handed to this user. They are given exactly
    // once: null = not yet (start-up seeding or the user-creation transaction does it and sets this),
    // set = never again, so a list the user emptied on purpose stays empty after every restart.
    // The migration marks every account that existed before this column.
    public DateTime? DefaultListsSeededAt { get; set; }

    // Countdown-Maske
    public bool   CountdownEnabled  { get; set; } = false;
    public string? CountdownItemsJson { get; set; }

    // 2FA/TOTP — TwoFactorSecret ist über EncryptionService verschlüsselt (gleiches Muster wie
    // BankConnection.EncryptedPin), nie im Klartext gespeichert. Recovery-Codes wie Passwörter
    // per BCrypt gehasht, nie im Klartext — nach Confirm() sind sie nur noch einmalig als
    // Klartext in der API-Antwort sichtbar, danach nicht mehr rekonstruierbar.
    public bool    TwoFactorEnabled            { get; set; } = false;
    public string? TwoFactorSecret             { get; set; }
    public string? TwoFactorRecoveryCodesJson  { get; set; }
    // TOTP time step (30 s counter) of the last accepted code. A code is only accepted for a
    // strictly later step, so an intercepted code cannot be replayed within its validity window.
    public long?   TwoFactorLastTimeStep       { get; set; }
    // Secret of a started but not yet confirmed (re-)setup, encrypted like TwoFactorSecret. Kept
    // apart so starting a setup never switches off or replaces the active TOTP: only a successful
    // confirm moves it into TwoFactorSecret (a hijacked session could otherwise disable 2FA by
    // merely starting a setup).
    public string? TwoFactorPendingSecret      { get; set; }

    // WebAuthn/FIDO2 — stabile, vom Username entkoppelte User-ID für die Ceremony (WebAuthn-
    // Konvention, Fido2User.Id), lazy beim ersten Registrieren erzeugt.
    public byte[]? WebAuthnUserHandle { get; set; }

    // ML.NET-Kategorie-Vorschlagsmodell (MlCategoryService) — trackt, wann/mit wie vielen
    // Transaktionen zuletzt trainiert wurde, damit MlTrainingBackgroundService nur bei
    // ausreichend neuen Daten seit dem letzten Training erneut trainiert (nicht bei jedem Tick).
    // Das Modell selbst wird nicht persistiert — nur dieser Zähler.
    public DateTime? MlModelTrainedAt      { get; set; }
    public int       MlModelTrainedTxCount { get; set; } = 0;

    [NotMapped]
    public bool IsAdmin => Role == "Administrator";

    // Reverse navs — see Account.Transactions for why these must stay JsonIgnore
    // (EF change-tracker fixup + no guard = O(n²) response blowup).
    [JsonIgnore] public List<Account>              Accounts              { get; set; } = [];
    [JsonIgnore] public List<Transaction>          Transactions          { get; set; } = [];
    [JsonIgnore] public List<Category>             Categories            { get; set; } = [];
    [JsonIgnore] public List<Budget>               Budgets               { get; set; } = [];
    [JsonIgnore] public List<Goal>                 Goals                 { get; set; } = [];
}
