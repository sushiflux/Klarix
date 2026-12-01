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
