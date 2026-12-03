namespace Klarix.Api.Localization;

public static partial class Messages
{
    // The Windows program: the window guard, endpoints that exist only on the server, and the program settings.
    public static class Desktop
    {
        public static readonly Msg AccessDenied = new(
            "Diese Anfrage kam nicht aus dem Klarix-Fenster.",
            "This request did not come from the Klarix window.");
        public static readonly Msg NotAvailable = new(
            "Im Windows-Programm nicht verfügbar.",
            "Not available in the Windows program.");
        public static readonly Msg EnabledNotBoolean = new(
            "„enabled“ muss true oder false sein.",
            "\"enabled\" must be true or false.");
        // {0} is the list of allowed values.
        public static readonly Msg TargetInvalid = new(
            "Unbekanntes Ziel. Erlaubt sind: {0}.",
            "Unknown target. Allowed values: {0}.");
        public static readonly Msg AutostartFailed = new(
            "„Mit Windows starten“ konnte nicht geändert werden. Die Ursache steht im Protokoll des Programms.",
            "\"Start with Windows\" could not be changed. The cause is in the program's log.");
        public static readonly Msg OpenFailed = new(
            "Der Ordner konnte nicht geöffnet werden. Die Ursache steht im Protokoll des Programms.",
            "The folder could not be opened. The cause is in the program's log.");
    }
}
