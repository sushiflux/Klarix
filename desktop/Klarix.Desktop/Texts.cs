using System.Globalization;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop;

/// <summary>
/// Every text the host itself shows (loading view, error dialog), German and English. The language is the one the page last reported
/// (<c>program.json</c>), else Windows' display language (German for German, English otherwise). The page's own texts live in the frontend.
/// </summary>
internal static class Texts
{
    public static string Language { get; set; } = "de";

    /// <summary>The program's language: the saved one when valid, else German for a German Windows display language, else English.</summary>
    public static string Resolve(string? saved, CultureInfo? windowsUi = null)
    {
        if (saved is "de" or "en") return saved;
        return (windowsUi ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName == "de" ? "de" : "en";
    }

    private static string T(string de, string en) => Language == "en" ? en : de;

    public static string Product => Brand.ProductName;

    // ---- loading view (contract 3.8) ----
    public static string Starting => T("Klarix wird gestartet …", "Starting Klarix …");

    public static string PreparingDatabase => T("Datenbank wird vorbereitet …", "Preparing the database …");

    public static string LoadingUi => T("Oberfläche wird geladen …", "Loading …");

    public static string Stopping => T("Klarix wird beendet …", "Closing Klarix …");

    public static string Updating => T("Update wird installiert …", "Installing the update …");

    public static string StageText(StartStage stage) => stage == StartStage.PreparingDatabase ? PreparingDatabase : Starting;

    // ---- error dialog ----
    public static string Copy => T("Kopieren", "Copy");

    public static string Copied => T("Kopiert", "Copied");

    public static string CopyFailed => T("Zwischenablage belegt", "Clipboard busy");

    public static string Quit => T("Beenden", "Quit");

    public static string ShowDetails => T("Technische Details anzeigen", "Show technical details");

    public static string HideDetails => T("Technische Details ausblenden", "Hide technical details");

    public static string OpenDataFolder => T("Datenordner öffnen", "Open data folder");

    public static string OpenLogFolder => T("Protokolle öffnen", "Open logs");

    public static string OpenDownloadPage => T("Download-Seite öffnen", "Open download page");

    public static string LogFileLine(string path) => T($"Protokolldatei: {path}", $"Log file: {path}");

    /// <summary>The headline of an error: its stable code and a short title.</summary>
    public static string Title(HostErrorCode code) => code switch
    {
        HostErrorCode.WebViewMissing => T("Das Fenster von Klarix kann nicht gestartet werden", "The Klarix window cannot be started"),
        HostErrorCode.ServerStartFailed => T("Klarix konnte nicht gestartet werden", "Klarix could not start"),
        HostErrorCode.UiNotLoaded => T("Die Oberfläche wurde nicht geladen", "The interface did not load"),
        HostErrorCode.DataFolderNotWritable => T("Der Datenordner ist nicht beschreibbar", "The data folder is not writable"),
        HostErrorCode.SecretsUnreadable => T("Die gespeicherten Schlüssel sind nicht lesbar", "The stored keys cannot be read"),
        HostErrorCode.ServerStopped => T("Der Hintergrunddienst von Klarix wurde unerwartet beendet", "The Klarix background service stopped unexpectedly"),
        HostErrorCode.WebViewProcessFailed => T("Ein Teil des Fensters ist ausgefallen", "A part of the window failed"),
        HostErrorCode.UpdateNotStarted => T("Das Update konnte nicht gestartet werden", "The update could not be started"),
        HostErrorCode.UnexpectedUiError => T("Unerwarteter Fehler im Fenster", "Unexpected error in the window"),
        _ => throw new ArgumentOutOfRangeException(nameof(code)),
    };

    /// <summary>What happened and what to do, in plain words; the technical text comes below it.</summary>
    public static string Description(HostErrorCode code) => code switch
    {
        HostErrorCode.WebViewMissing => T(
            "Klarix zeigt seine Oberfläche mit der Microsoft-Komponente „WebView2 Runtime“. Sie gehört zu Windows 11, fehlt aber auf diesem PC oder ist beschädigt. Installiere sie von der Microsoft-Seite (kostenlos) und starte Klarix danach neu.",
            "Klarix shows its interface with Microsoft's \"WebView2 Runtime\". It is part of Windows 11 but is missing on this PC or damaged. Install it from Microsoft's page (free) and start Klarix again."),
        HostErrorCode.ServerStartFailed => T(
            "Der Hintergrunddienst von Klarix ist nicht hochgekommen (Datenbank, Port oder Schlüssel). Die genaue Ursache steht in den technischen Details und im Protokoll.",
            "The background service of Klarix did not come up (database, port or keys). The exact cause is in the technical details and in the log."),
        HostErrorCode.UiNotLoaded => T(
            "Der Hintergrunddienst läuft, aber die Oberfläche wurde nicht geladen oder hat sich nicht gemeldet. Starte Klarix neu; hilft das nicht, nenne den Code und die technischen Details.",
            "The background service is running, but the interface did not load or did not report in. Start Klarix again; if that does not help, give the code and the technical details."),
        HostErrorCode.DataFolderNotWritable => T(
            "Klarix speichert alles im Datenordner. Er lässt sich nicht beschreiben (Rechte, voller Datenträger oder von einem anderen Programm gesperrt). Prüfe den Ordner und starte Klarix neu.",
            "Klarix keeps everything in its data folder. It cannot be written to (permissions, a full drive or locked by another program). Check the folder and start Klarix again."),
        HostErrorCode.SecretsUnreadable => T(
            "Die Datei klarix-secrets.dat mit den Schlüsseln dieser Installation ist beschädigt oder gehört zu einem anderen Windows-Konto. Klarix überschreibt sie nicht, weil gespeicherte Bank-PINs sonst unlesbar würden. Mit dem ursprünglichen Windows-Konto geht es weiter; sonst sichere die Datei, lösche sie und gib die Bank-PINs neu ein.",
            "The file klarix-secrets.dat with this installation's keys is damaged or belongs to another Windows account. Klarix does not overwrite it, because stored bank PINs would become unreadable. With the original Windows account it works; otherwise back the file up, delete it and enter the bank PINs again."),
        HostErrorCode.ServerStopped => T(
            "Der Hintergrunddienst von Klarix hat sich beendet, ohne dass du das Fenster geschlossen hast. Starte Klarix neu; die Ursache steht im Protokoll.",
            "The background service of Klarix stopped without you closing the window. Start Klarix again; the cause is in the log."),
        HostErrorCode.WebViewProcessFailed => T(
            "Der Browser-Teil des Fensters (WebView2) ist ausgefallen. Starte Klarix neu.",
            "The browser part of the window (WebView2) failed. Start Klarix again."),
        HostErrorCode.UpdateNotStarted => T(
            "Das vorbereitete Update konnte nicht gestartet werden. Die installierte Version bleibt unverändert und läuft weiter.",
            "The prepared update could not be started. The installed version stays as it is and keeps working."),
        HostErrorCode.UnexpectedUiError => T(
            "Im Fenster ist ein unerwarteter Fehler aufgetreten. Kopiere die Meldung, bevor du Klarix weiter benutzt.",
            "An unexpected error occurred in the window. Copy the message before you carry on."),
        _ => throw new ArgumentOutOfRangeException(nameof(code)),
    };
}
