namespace Klarix.Api.Localization;

public static partial class Messages
{
    // Bank connections and the sync with the bank. {0} is always the host name of the bank server,
    // never the complete address (it may carry a path, a query or credentials).
    public static class Bank
    {
        public static readonly Msg ConnectionNotFound = new(
            "Bankverbindung nicht gefunden.",
            "Bank connection not found.");
        public static readonly Msg SyncNotFound = new(
            "Synchronisation nicht gefunden oder bereits beendet.",
            "Sync not found or already finished.");
        public static readonly Msg UrlNotHttps = new(
            "Die FinTS-Adresse muss eine vollständige https://-Adresse sein.",
            "The FinTS address must be a complete https:// address.");
        public static readonly Msg CredentialsRequired = new(
            "Anmeldename und PIN sind beim Anlegen Pflicht.",
            "Login name and PIN are required when creating a connection.");

        public static readonly Msg UnknownHost = new(
            "unbekannter Host",
            "unknown host");
        public static readonly Msg NoBankResponse = new(
            "(keine Rückmeldung)",
            "(no response)");

        // Why the connection to the bank server failed; the {1} of Unreachable.
        public static readonly Msg ReasonConnectFailed = new(
            "Die Verbindung konnte nicht aufgebaut werden.",
            "The connection could not be established.");
        public static readonly Msg ReasonConnectionRefused = new(
            "Der Server hat die Verbindung abgelehnt.",
            "The server refused the connection.");
        public static readonly Msg ReasonNetworkUnreachable = new(
            "Der Server ist im Netzwerk nicht erreichbar.",
            "The server cannot be reached on the network.");

        public static readonly Msg AddressRefused = new(
            "Die FinTS-Adresse ({0}) ist nicht zulässig: Klarix verbindet sich nur mit Bank-Servern im Internet. " +
            "Der Name muss sich zu einer öffentlichen Adresse auflösen lassen; Adressen im lokalen Netz oder auf diesem Server sind gesperrt. " +
            "Bitte die FinTS-Adresse prüfen.",
            "The FinTS address ({0}) is not allowed: Klarix only connects to bank servers on the internet. " +
            "The name must resolve to a public address; addresses on the local network or on this server are blocked. " +
            "Please check the FinTS address.");
        public static readonly Msg Unreachable = new(
            "Bank-Server nicht erreichbar ({0}): {1} Bitte FinTS-Adresse und Internetverbindung prüfen.",
            "Bank server not reachable ({0}): {1} Please check the FinTS address and your internet connection.");
        public static readonly Msg Timeout = new(
            "Der Bank-Server ({0}) antwortet nicht innerhalb der Zeitgrenze. Bitte später erneut versuchen oder die FinTS-Adresse prüfen.",
            "The bank server ({0}) did not answer within the time limit. Please try again later or check the FinTS address.");
        public static readonly Msg TlsFailed = new(
            "Die gesicherte Verbindung (TLS) zum Bank-Server ({0}) konnte nicht aufgebaut werden: Das Zertifikat wird nicht akzeptiert oder der Server spricht kein TLS. Bitte FinTS-Adresse prüfen.",
            "The secure connection (TLS) to the bank server ({0}) could not be established: the certificate is not accepted or the server does not speak TLS. Please check the FinTS address.");
        public static readonly Msg HttpStatus = new(
            "Der Bank-Server ({0}) hat mit HTTP-Status {1} statt mit einer FinTS-Antwort geantwortet. Die FinTS-Adresse stimmt vermutlich nicht.",
            "The bank server ({0}) answered with HTTP status {1} instead of a FinTS response. The FinTS address is probably wrong.");
        public static readonly Msg InvalidResponse = new(
            "Der Bank-Server ({0}) hat keine gültige FinTS-Antwort geliefert. Die FinTS-Adresse stimmt vermutlich nicht.",
            "The bank server ({0}) did not return a valid FinTS response. The FinTS address is probably wrong.");

        // The sync itself. {0} of ApprovalPending and Rejected is the wording of the bank (as it sent it).
        public static readonly Msg SyncFailed = new(
            "Synchronisation mit der Bank fehlgeschlagen.",
            "Syncing with the bank failed.");
        public static readonly Msg SyncRejectedFallback = new(
            "Synchronisation mit der Bank fehlgeschlagen",
            "Syncing with the bank failed");
        public static readonly Msg TransactionsRejectedFallback = new(
            "Transaktionen konnten nicht abgerufen werden",
            "Transactions could not be fetched");
        public static readonly Msg ConnectionMissing = new(
            "Verbindung nicht gefunden",
            "Connection not found");
        public static readonly Msg NoAccountLinked = new(
            "Kein Klarix-Konto verknüpft",
            "No Klarix account linked");
        public static readonly Msg CredentialsUnreadable = new(
            "Die gespeicherten Bank-Zugangsdaten lassen sich nicht entschlüsseln (wurde Encryption:Key geändert?). Bitte die Zugangsdaten neu eingeben.",
            "The stored bank credentials cannot be decrypted (was Encryption:Key changed?). Please enter the credentials again.");
        public static readonly Msg ApprovalPending = new(
            "Die Bank wartet noch auf die Freigabe: Die Anfrage wurde in der Banking-App nicht rechtzeitig bestätigt. " +
            "Bitte den Abruf erneut starten und die Anfrage in der App bestätigen. Rückmeldung der Bank: {0}",
            "The bank is still waiting for approval: the request was not confirmed in the banking app in time. " +
            "Please start the fetch again and confirm the request in the app. Response of the bank: {0}");
        public static readonly Msg Rejected = new(
            "Die Bank hat den Abruf abgelehnt: {0}",
            "The bank rejected the request: {0}");
        public static readonly Msg Unexpected = new(
            "Unerwarteter Fehler beim Bank-Abruf (Fehler-ID {0}). Details stehen im Server-Log.",
            "Unexpected error while fetching from the bank (error ID {0}). Details are in the server log.");
    }

    // The update check for administrators.
    public static class Update
    {
        public static readonly Msg NetworkFailed = new(
            "Die Update-Prüfung ist fehlgeschlagen: api.github.com ist nicht erreichbar oder antwortet unerwartet ({0}).",
            "The update check failed: api.github.com is not reachable or answers unexpectedly ({0}).");
        public static readonly Msg ResponseTooLarge = new(
            "Die Release-Quelle hat eine unerwartet große Antwort geliefert. Die Update-Prüfung wurde abgebrochen.",
            "The release source returned an unexpectedly large response. The update check was aborted.");
        public static readonly Msg ResponseNotAList = new(
            "Die Release-Quelle hat eine unerwartete Antwort geliefert (keine Liste von Releases).",
            "The release source returned an unexpected response (not a list of releases).");
        public static readonly Msg SourceNotFound = new(
            "Die Release-Quelle antwortet mit 404: Das Repository {0} ist nicht öffentlich erreichbar oder existiert nicht. Nach Updates kann erst gesucht werden, wenn die Releases öffentlich einsehbar sind.",
            "The release source answers with 404: the repository {0} is not publicly reachable or does not exist. Updates can only be checked once the releases are publicly visible.");
        // {1} is empty or RateLimitedUntil.
        public static readonly Msg RateLimited = new(
            "GitHub begrenzt die Anfragen von dieser Adresse (HTTP {0}).{1}",
            "GitHub is limiting requests from this address (HTTP {0}).{1}");
        public static readonly Msg RateLimitedUntil = new(
            " Nächster Versuch möglich ab {0:yyyy-MM-dd HH:mm} UTC.",
            " Next attempt possible from {0:yyyy-MM-dd HH:mm} UTC.");
        public static readonly Msg HttpFailed = new(
            "Die Release-Quelle antwortet mit HTTP {0}. Die Update-Prüfung ist fehlgeschlagen.",
            "The release source answers with HTTP {0}. The update check failed.");
    }
}
