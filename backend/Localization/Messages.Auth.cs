namespace Klarix.Api.Localization;

public static partial class Messages
{
    // Sign-in, sessions, step-up, first-run setup.
    public static class Auth
    {
        public static readonly Msg TokenExpired = new(
            "Deine Anmeldung ist abgelaufen. Bitte melde dich erneut an.",
            "Your sign-in has expired. Please sign in again.");
        public static readonly Msg SessionRevoked = new(
            "Deine Sitzung wurde beendet, weil sich Passwort, Rolle oder Konto geändert haben. Bitte melde dich erneut an.",
            "Your session was ended because the password, role or account changed. Please sign in again.");
        public static readonly Msg NotSignedIn = new(
            "Nicht angemeldet.",
            "Not signed in.");
        public static readonly Msg AdminOnly = new(
            "Diese Funktion ist Administratoren vorbehalten.",
            "This function is reserved for administrators.");
        public static readonly Msg AccountGone = new(
            "Dein Benutzerkonto existiert nicht mehr.",
            "Your user account no longer exists.");

        // Lock-outs. {0} is a span of time (Units).
        public static readonly Msg AccountLocked = new(
            "Zu viele fehlgeschlagene Versuche für dieses Konto. Bitte in {0} erneut versuchen.",
            "Too many failed attempts for this account. Please try again in {0}.");
        public static readonly Msg PasswordLocked = new(
            "Zu viele falsche Passworteingaben. Bitte in {0} erneut versuchen.",
            "Too many wrong password entries. Please try again in {0}.");

        public static readonly Msg InvalidCredentials = new(
            "Benutzername oder Passwort falsch.",
            "User name or password is wrong.");

        // Second factor during sign-in.
        public static readonly Msg SignInExpired = new(
            "Anmeldevorgang abgelaufen. Bitte melde dich erneut an.",
            "The sign-in has timed out. Please sign in again.");
        public static readonly Msg TooManyWrongCodes = new(
            "Zu viele falsche Codes. Bitte melde dich erneut mit Passwort an.",
            "Too many wrong codes. Please sign in again with your password.");
        public static readonly Msg TooManyFailedAttempts = new(
            "Zu viele Fehlversuche. Bitte melde dich erneut mit Passwort an.",
            "Too many failed attempts. Please sign in again with your password.");
        public static readonly Msg CodeInvalidAttemptsLeft = new(
            "Code ungültig oder bereits verwendet. Noch {0} Versuch(e).",
            "Code invalid or already used. {0} attempt(s) left.");
        public static readonly Msg SecurityKeyResponseBroken = new(
            "Die Antwort des Sicherheitsschlüssels ist unvollständig oder beschädigt.",
            "The response of the security key is incomplete or damaged.");
        // Windows program: the account's only second factor is a passkey or security key, which cannot be used there. Signing in
        // with the password alone would weaken the protection the owner of the account chose, so the sign-in is refused.
        public static readonly Msg PasskeyOnlyUnavailable = new(
            "Dieses Konto ist nur mit einem Passkey oder Sicherheitsschlüssel als zweitem Faktor geschützt. Passkeys funktionieren im Windows-Programm nicht, deshalb ist die Anmeldung hier gesperrt: Mit dem Passwort allein wäre das Konto schwächer geschützt. So geht es weiter: Melde dich dort an, wo Passkeys funktionieren (zum Beispiel im Browser auf dem Server), und richte zusätzlich eine Authenticator-App ein (Benutzermenü oben rechts, Einstellungen, Tab „Sicherheit“, Bereich „Zwei-Faktor-Authentifizierung“, „Aktivieren“). Oder bitte einen Administrator, die Zwei-Faktor-Anmeldung dieses Kontos zurückzusetzen.",
            "This account is protected only by a passkey or security key as its second factor. Passkeys do not work in the Windows program, so signing in here is blocked: with the password alone the account would be less protected. How to continue: sign in where passkeys work (for example in the browser on the server) and also set up an authenticator app (user menu at the top right, Settings, \"Security\" tab, \"Two-factor authentication\" section, \"Turn on\"). Or ask an administrator to reset the two-factor sign-in of this account.");
        public static readonly Msg SecurityKeyNotAccepted = new(
            "Sicherheitsschlüssel wurde nicht akzeptiert.",
            "The security key was not accepted.");
        public static readonly Msg PasskeyResponseBroken = new(
            "Die Antwort des Passkeys ist unvollständig oder beschädigt.",
            "The response of the passkey is incomplete or damaged.");
        public static readonly Msg PasskeyNotAccepted = new(
            "Passkey wurde nicht akzeptiert.",
            "The passkey was not accepted.");
        public static readonly Msg PasskeyWithoutAccount = new(
            "Zu diesem Passkey gibt es kein Konto mehr.",
            "There is no longer an account for this passkey.");

        // Session refresh.
        public static readonly Msg RefreshMissing = new(
            "Keine Sitzung vorhanden. Bitte melde dich an.",
            "There is no session. Please sign in.");
        public static readonly Msg RefreshConflict = new(
            "Die Sitzung wurde gerade in einem anderen Tab erneuert. Bitte die Anfrage wiederholen.",
            "The session was just renewed in another tab. Please repeat the request.");
        public static readonly Msg RefreshReused = new(
            "Sitzung aus Sicherheitsgründen beendet: Ein bereits verbrauchtes Sitzungs-Token wurde erneut verwendet. Bitte melde dich neu an.",
            "Session ended for security reasons: a session token that had already been used was used again. Please sign in again.");
        public static readonly Msg RefreshExpired = new(
            "Sitzung abgelaufen. Bitte melde dich neu an.",
            "The session has expired. Please sign in again.");
        public static readonly Msg RefreshInvalid = new(
            "Sitzung ungültig oder beendet. Bitte melde dich neu an.",
            "The session is invalid or has ended. Please sign in again.");

        // Step-up (re-confirming an action with the password).
        public static readonly Msg StepUpRequired = new(
            "Bitte bestätige diese Aktion erneut mit deinem Passwort.",
            "Please confirm this action again with your password.");
        public static readonly Msg StepUpRequiredForNewSetup = new(
            "Bitte bestätige die neue Einrichtung mit deinem Passwort und dem aktuellen Code aus deiner Authenticator-App.",
            "Please confirm the new setup with your password and the current code from your authenticator app.");
        public static readonly Msg StepUpPasswordWrong = new(
            "Passwort ist falsch.",
            "The password is wrong.");
        public static readonly Msg StepUpCodeMissing = new(
            "Bitte gib zusätzlich den Code aus deiner Authenticator-App ein.",
            "Please also enter the code from your authenticator app.");
        public static readonly Msg StepUpCodeInvalid = new(
            "Code ungültig oder bereits verwendet.",
            "Code invalid or already used.");

        // Forced steps after sign-in.
        public static readonly Msg PasswordChangeRequired = new(
            "Bitte ändere zuerst dein Passwort. Vorher sind keine anderen Funktionen verfügbar.",
            "Please change your password first. No other functions are available before that.");
        public static readonly Msg TwoFactorSetupRequired = new(
            "Bitte richte zuerst die Zwei-Faktor-Anmeldung ein. Der Administrator hat sie für alle Konten verpflichtend gemacht.",
            "Please set up two-factor sign-in first. The administrator has made it mandatory for all accounts.");

        // First-run setup. {0} is the name of the code file.
        public static readonly Msg SetupAlreadyDone = new(
            "Die Ersteinrichtung ist bereits abgeschlossen. Bitte melde dich an.",
            "The initial setup is already complete. Please sign in.");
        public static readonly Msg SetupCodeFileMissing = new(
            "Die Datei {0} im Datenordner fehlt. Starte Klarix neu, dann wird ein neuer Setup-Code erzeugt.",
            "The file {0} is missing in the data folder. Restart Klarix to generate a new setup code.");
        public static readonly Msg SetupCodeWrong = new(
            "Setup-Code ist falsch. Er steht in der Datei {0} im Datenordner auf dem Server, bei Docker und Unraid auch im Container-Log.",
            "The setup code is wrong. It is in the file {0} in the data folder on the server, and with Docker and Unraid also in the container log.");

        // Hint for the live validation of the sign-in and setup forms (GET /api/auth/rules).
        public static readonly Msg UsernamePatternHint = new(
            "Benutzername darf nur Buchstaben, Ziffern und . _ - @ enthalten.",
            "Only letters, digits and . _ - @ are allowed in the user name.");
    }

    // Authenticator app (TOTP) and passkeys / security keys.
    public static class SecondFactor
    {
        public static readonly Msg NoSetupPending = new(
            "Es läuft keine 2FA-Einrichtung. Bitte die Einrichtung neu starten.",
            "No two-factor setup is in progress. Please start the setup again.");
        public static readonly Msg SetupCodeInvalid = new(
            "Code ungültig. Bitte den aktuellen Code aus der Authenticator-App eingeben.",
            "Code invalid. Please enter the current code from the authenticator app.");
        public static readonly Msg PasswordWrong = new(
            "Das Passwort ist falsch.",
            "The password is wrong.");
        public static readonly Msg RequiredByAdmin = new(
            "Zwei-Faktor-Anmeldung ist vom Administrator für alle Konten vorgeschrieben und kann nicht deaktiviert werden.",
            "Two-factor sign-in is required for all accounts by the administrator and cannot be turned off.");
        // Windows program: the account has a passkey or security key, which cannot be used there. Without the authenticator app the
        // account would have only that key as its second factor and could not sign in to the program any more.
        public static readonly Msg DisableBlockedByPasskey = new(
            "Die Authenticator-App bleibt eingeschaltet: Dieses Konto hat auch einen Passkey oder Sicherheitsschlüssel, und der funktioniert im Windows-Programm nicht. Ohne die Authenticator-App könntest du dich hier nicht mehr anmelden. So geht es weiter: Entferne zuerst die gespeicherten Passkeys und Sicherheitsschlüssel (Benutzermenü oben rechts, Einstellungen, Tab „Sicherheit“, Bereich „Sicherheitsschlüssel und Passkeys“) und schalte die Authenticator-App danach aus.",
            "The authenticator app stays on: this account also has a passkey or security key, and that does not work in the Windows program. Without the authenticator app you could no longer sign in here. How to continue: first remove the stored passkeys and security keys (user menu at the top right, Settings, \"Security\" tab, \"Security keys and passkeys\" section), then turn the authenticator app off.");

        public static readonly Msg RegistrationExpired = new(
            "Registrierung abgelaufen (5 Minuten). Bitte erneut starten.",
            "The registration has timed out (5 minutes). Please start again.");
        public static readonly Msg RegistrationRejected = new(
            "Der Sicherheitsschlüssel konnte nicht registriert werden: Seine Antwort wurde nicht akzeptiert. Bitte erneut versuchen.",
            "The security key could not be registered: its response was not accepted. Please try again.");
        public static readonly Msg AssertionExpired = new(
            "Anmeldevorgang abgelaufen (5 Minuten). Bitte erneut versuchen.",
            "The sign-in has timed out (5 minutes). Please try again.");
        public static readonly Msg CredentialUnknown = new(
            "Dieser Sicherheitsschlüssel bzw. Passkey ist in Klarix nicht registriert.",
            "This security key or passkey is not registered in Klarix.");
        public static readonly Msg CredentialOfAnotherAccount = new(
            "Dieser Sicherheitsschlüssel gehört nicht zu dem Konto, das sich gerade anmeldet.",
            "This security key does not belong to the account that is signing in.");
        public static readonly Msg AssertionRejected = new(
            "Die Antwort des Sicherheitsschlüssels wurde nicht akzeptiert (Signatur, Herkunft oder Zähler stimmen nicht).",
            "The response of the security key was not accepted (signature, origin or counter do not match).");
        public static readonly Msg CredentialNotFound = new(
            "Passkey oder Sicherheitsschlüssel nicht gefunden.",
            "Passkey or security key not found.");
    }

    // Passwords and the password policy.
    public static class Password
    {
        public static readonly Msg CurrentWrong = new(
            "Das aktuelle Passwort ist falsch.",
            "The current password is wrong.");
        public static readonly Msg MustDiffer = new(
            "Das neue Passwort muss sich vom aktuellen unterscheiden.",
            "The new password must be different from the current one.");
        public static readonly Msg TooLong = new(
            "Passwort darf höchstens {0} Zeichen lang sein.",
            "The password may be at most {0} characters long.");
        public static readonly Msg TooShort = new(
            "Passwort muss mindestens {0} Zeichen lang sein.",
            "The password must be at least {0} characters long.");
        public static readonly Msg NeedsUppercase = new(
            "Passwort muss mindestens einen Großbuchstaben enthalten.",
            "The password must contain at least one uppercase letter.");
        public static readonly Msg NeedsNumber = new(
            "Passwort muss mindestens eine Zahl enthalten.",
            "The password must contain at least one number.");
    }

    // User accounts and their administration.
    public static class Users
    {
        public static readonly Msg UsernameTaken = new(
            "Benutzername ist bereits vergeben.",
            "This user name is already taken.");
        public static readonly Msg UsernameEmpty = new(
            "Benutzername darf nicht leer sein.",
            "The user name must not be empty.");
        public static readonly Msg UsernameTooLong = new(
            "Benutzername darf höchstens {0} Zeichen lang sein.",
            "The user name may be at most {0} characters long.");
        public static readonly Msg UsernameCharacters = new(
            "Benutzername darf nur Buchstaben, Ziffern und . _ - @ enthalten.",
            "Only letters, digits and . _ - @ are allowed in the user name.");
        // The wording is fixed: the frontend reserves room for it.
        public static readonly Msg UsernameMixedScripts = new(
            "Benutzername darf nicht Buchstaben aus verschiedenen Schriften mischen (z. B. lateinische und kyrillische oder griechische Buchstaben), weil sie sich zum Verwechseln ähnlich sehen können.",
            "The user name must not mix letters from different scripts (e.g. Latin and Cyrillic or Greek letters), because they can look confusingly alike.");
        public static readonly Msg RoleInvalid = new(
            "Ungültige Rolle „{0}“. Erlaubt: {1}.",
            "Invalid role \"{0}\". Allowed: {1}.");
        public static readonly Msg LastAdminMustRemain = new(
            "Mindestens ein Administrator muss verbleiben.",
            "At least one administrator must remain.");
        public static readonly Msg LastAdminCannotBeDeleted = new(
            "Der letzte Administrator kann nicht gelöscht werden.",
            "The last administrator cannot be deleted.");
        public static readonly Msg CannotDeleteSelf = new(
            "Du kannst dein eigenes Konto nicht löschen.",
            "You cannot delete your own account.");
        public static readonly Msg NotFound = new(
            "Benutzer mit der Id {0} nicht gefunden.",
            "No user with the Id {0} was found.");
    }
}
