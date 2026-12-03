namespace Klarix.Api.Localization;

public static partial class Messages
{
    // Instance settings, maintenance mode and module switches.
    public static class Settings
    {
        public static readonly Msg Summary = new(
            "Einige Einstellungen sind ungültig. Die Hinweise stehen bei den jeweiligen Feldern.",
            "Some settings are invalid. The notes are shown at the respective fields.");
        public static readonly Msg MinLengthRange = new(
            "Die Mindestlänge muss zwischen {0} und {1} Zeichen liegen.",
            "The minimum length must be between {0} and {1} characters.");
        public static readonly Msg AllowedValues = new(
            "Erlaubt sind: {0}.",
            "Allowed values: {0}.");
        public static readonly Msg BannerTextRequired = new(
            "Bitte gib einen Text für das Banner ein oder schalte das Banner aus.",
            "Please enter a text for the banner or switch the banner off.");

        public static readonly Msg MaintenanceDefault = new(
            "Klarix wird gerade gewartet. Bitte versuche es in einigen Minuten erneut.",
            "Klarix is currently under maintenance. Please try again in a few minutes.");
        // {0} is the name of the module (Modules).
        public static readonly Msg FeatureDisabled = new(
            "„{0}“ ist vom Administrator deaktiviert.",
            "\"{0}\" has been disabled by the administrator.");
    }

    // Names of the modules an administrator can switch off.
    public static class Modules
    {
        public static readonly Msg Goals = new("Sparziele", "Savings goals");
        public static readonly Msg Debts = new("Kredite & Schulden", "Loans & debts");
        public static readonly Msg Budgets = new("Budget-Planer", "Budget planner");
    }

    // Backups of the SQLite database (codes backup.*).
    public static class Backups
    {
        public static readonly Msg Busy = new(
            "Es läuft bereits eine Sicherung. Versuche es in einer Minute erneut.",
            "A backup is already running. Try again in a minute.");
        // {0} backup folder, {1} MB needed, {2} MB free.
        public static readonly Msg DiskSpace = new(
            "Zu wenig Platz für die Sicherung in {0}: {1} MB nötig, {2} MB frei.",
            "Not enough space for the backup in {0}: {1} MB needed, {2} MB free.");
        // {0} error id (the details are only in the server log).
        public static readonly Msg Failed = new(
            "Die Sicherung ist fehlgeschlagen (Fehler-ID {0}). Die Einzelheiten stehen im Server-Log.",
            "The backup failed (error ID {0}). The details are in the server log.");
    }

    // The licence page.
    public static class About
    {
        public static readonly Msg LicensesMissing = new(
            "Die Lizenzliste ist in dieser Installation nicht enthalten.",
            "The license list is not included in this installation.");
        public static readonly Msg LicensesTooLarge = new(
            "Die Lizenzliste ist ungültig (zu groß).",
            "The license list is invalid (too large).");
        public static readonly Msg LicensesUnreadable = new(
            "Die Lizenzliste konnte nicht gelesen werden.",
            "The license list could not be read.");
    }
}
