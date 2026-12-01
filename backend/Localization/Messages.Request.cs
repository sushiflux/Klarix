namespace Klarix.Api.Localization;

// The catalogue of every user-facing text of the API, German and English side by side. One static
// field per text, grouped by area in the files Messages.*.cs. Rules:
//  - every text has both languages; the English is natural, not word for word, and says just as
//    concretely what went wrong;
//  - values go in as numbered placeholders ({0}, {1:0.###}) in both languages and are bound with
//    With(...) at the place that knows them;
//  - the error codes (ErrorCodes) stay the same in every language, only the text follows the request.
// MessagesTests checks that no field lacks its English version or loses a placeholder in translation.
// Not part of it on purpose: operator log lines and the activity log (German), release notes and
// data the user or an administrator wrote.
public static partial class Messages
{
    // Request pipeline: what the middleware and the status-code fallbacks answer.
    public static class Request
    {
        public static readonly Msg SignInPlease = new(
            "Bitte melde dich an.",
            "Please sign in.");
        public static readonly Msg NoPermission = new(
            "Dafür fehlt dir die Berechtigung.",
            "You do not have permission for this.");
        public static readonly Msg ApiAddressUnknown = new(
            "Diese API-Adresse gibt es nicht.",
            "This API address does not exist.");
        public static readonly Msg ConflictWithState = new(
            "Die Anfrage passt nicht zum aktuellen Stand der Daten.",
            "The request does not match the current state of the data.");
        public static readonly Msg MethodNotAllowed = new(
            "Diese Methode ist für die API-Adresse nicht erlaubt.",
            "This method is not allowed for this API address.");
        public static readonly Msg JsonExpected = new(
            "Erwartet wird JSON (Content-Type: application/json).",
            "JSON is expected (Content-Type: application/json).");
        public static readonly Msg TooLarge = new(
            "Die Anfrage ist zu groß (höchstens {0} KB).",
            "The request is too large (at most {0} KB).");
        public static readonly Msg InternalShort = new(
            "Interner Fehler. Bitte versuche es später erneut.",
            "Internal error. Please try again later.");
        public static readonly Msg Internal = new(
            "Interner Fehler. Bitte versuche es später erneut; mit der Fehler-ID findet der Administrator die Ursache im Server-Log.",
            "Internal error. Please try again later; with the error ID the administrator can find the cause in the server log.");
        public static readonly Msg Rejected = new(
            "Die Anfrage wurde abgelehnt.",
            "The request was rejected.");
        public static readonly Msg Malformed = new(
            "Die Anfrage ist ungültig aufgebaut.",
            "The request is malformed.");
        public static readonly Msg ConcurrentChange = new(
            "Die Daten wurden gerade gleichzeitig geändert. Bitte versuche es noch einmal.",
            "The data was just changed at the same time. Please try again.");
        public static readonly Msg TooManyRequests = new(
            "Zu viele Anfragen. Bitte warte {0} und versuche es dann erneut.",
            "Too many requests. Please wait {0} and then try again.");
        public static readonly Msg HostNotAllowed = new(
            "Unbekannter Hostname „{0}“. Der Betreiber muss ihn in ALLOWED_HOSTS eintragen.",
            "Unknown host name \"{0}\". The operator must add it to ALLOWED_HOSTS.");
        public static readonly Msg CsrfHeaderMissing = new(
            "Anfrage abgelehnt: Der Header {0} fehlt. Bitte die Seite neu laden.",
            "Request rejected: the {0} header is missing. Please reload the page.");
    }

    // Field and body validation (400 validation_failed and its per-field texts).
    public static class Validation
    {
        public static readonly Msg Summary = new(
            "Einige Eingaben sind ungültig. Die Hinweise stehen bei den jeweiligen Feldern.",
            "Some entries are invalid. The notes are shown at the respective fields.");
        public static readonly Msg Required = new(
            "Pflichtfeld.",
            "Required.");
        public static readonly Msg RequiredMissing = new(
            "Pflichtfeld fehlt.",
            "Required field is missing.");
        public static readonly Msg MaxLength = new(
            "Höchstens {0} Zeichen erlaubt.",
            "At most {0} characters allowed.");
        public static readonly Msg MaxItems = new(
            "Höchstens {0} Einträge pro Anfrage.",
            "At most {0} entries per request.");
        public static readonly Msg AmountPositive = new(
            "Der Betrag muss größer als 0 sein.",
            "The amount must be greater than 0.");
        public static readonly Msg AmountNotNegative = new(
            "Der Betrag darf nicht negativ sein.",
            "The amount must not be negative.");
        public static readonly Msg AtMost = new(
            "Höchstens {0:0.###} erlaubt.",
            "At most {0:0.###} allowed.");
        public static readonly Msg WholeNumbersOnly = new(
            "Nur ganze Zahlen erlaubt.",
            "Only whole numbers allowed.");
        public static readonly Msg MaxDecimals = new(
            "Höchstens {0} Nachkommastellen erlaubt.",
            "At most {0} decimal places allowed.");
        public static readonly Msg ValueRange = new(
            "Erlaubt sind Werte von {0} bis {1}.",
            "Allowed values are {0} to {1}.");
        public static readonly Msg YearRange = new(
            "Das Jahr muss zwischen {0} und {1} liegen.",
            "The year must be between {0} and {1}.");
        public static readonly Msg InvalidValue = new(
            "Ungültiger Wert.",
            "Invalid value.");
        public static readonly Msg BodyNotJson = new(
            "Die Anfrage enthält kein gültiges JSON.",
            "The request does not contain valid JSON.");
        public static readonly Msg RequestInvalid = new(
            "Die Anfrage ist ungültig.",
            "The request is invalid.");
        public static readonly Msg BankCodeDigits = new(
            "Die Bankleitzahl hat höchstens 8 Ziffern.",
            "The bank code has at most 8 digits.");
        // The account of a savings goal or loan. The wording is fixed: the frontend reserves room for it.
        public static readonly Msg AccountNotOwned = new(
            "Das gewählte Konto (Id {0}) wurde nicht gefunden oder gehört nicht zu dir.",
            "The selected account (Id {0}) was not found or does not belong to you.");
    }

    // Spans of time inside a sentence, with the singular where it matters.
    public static class Units
    {
        public static readonly Msg Minute = new("{0} Minute", "{0} minute");
        public static readonly Msg MinutesMany = new("{0} Minuten", "{0} minutes");
        public static readonly Msg Second = new("{0} Sekunde", "{0} second");
        public static readonly Msg SecondsMany = new("{0} Sekunden", "{0} seconds");

        public static Msg Minutes(int count) => (count == 1 ? Minute : MinutesMany).With(count);
        public static Msg Seconds(int count) => (count == 1 ? Second : SecondsMany).With(count);
    }
}
