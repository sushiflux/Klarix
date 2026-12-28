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
        HostErrorCode.DataFolderNotOwn => T("Klarix kann diesen Datenordner nicht verwenden", "Klarix cannot use this data folder"),
        HostErrorCode.ServerStopped => T("Der Hintergrunddienst von Klarix wurde unerwartet beendet", "The Klarix background service stopped unexpectedly"),
        HostErrorCode.WebViewProcessFailed => T("Ein Teil des Fensters ist ausgefallen", "A part of the window failed"),
        HostErrorCode.UpdateNotStarted => T("Das Update konnte nicht gestartet werden", "The update could not be started"),
        HostErrorCode.UnexpectedUiError => T("Unerwarteter Fehler im Fenster", "Unexpected error in the window"),
        _ => throw new ArgumentOutOfRangeException(nameof(code)),
    };

    /// <summary>What speaks against the data folder: the folder, the first entry found and the real reason.</summary>
    public static string DataFolderFinding(DataFolderRefusal refusal)
    {
        var entry = refusal.Found.Path;
        var folder = T($"Datenordner: {refusal.Folder}", $"Data folder: {refusal.Folder}");
        var reason = refusal.Found.Kind switch
        {
            DataFolderProtection.ForeignKind.Name => T(
                $"Darin liegt etwas, das nicht zu Klarix gehört: {entry}. Neben fremden Dateien kann Klarix deine Daten nicht durchgehend vor anderen Konten und Programmen schützen.",
                $"It holds something that is not Klarix's: {entry}. Next to other files, Klarix cannot protect your data from other accounts and programs at all times."),
            DataFolderProtection.ForeignKind.Link => T(
                $"Darin liegt eine Umleitung an einen anderen Ort (Junction, symbolischer Link oder Platzhalter eines Cloud-Speichers): {entry}. Was dahinter liegt, kann Klarix nicht schützen. Nimm die echten Dateien in den neuen Ordner mit, nicht die Umleitung.",
                $"It holds a redirection to another place (junction, symbolic link or placeholder of a cloud storage): {entry}. Klarix cannot protect what is behind it. Take the real files to the new folder, not the redirection."),
            DataFolderProtection.ForeignKind.Owner => (refusal.AboutFolder
                ? T("Der Ordner gehört einem anderen Windows-Konto.", "The folder belongs to another Windows account.")
                : T($"Darin gehört etwas einem anderen Windows-Konto: {entry}.", $"Something in it belongs to another Windows account: {entry}.")) + " " + T(
                "Dieses Konto könnte sich jederzeit Zugriff verschaffen. Kopiere die Dateien von Klarix hier, statt sie zu verschieben: Erst die Kopien gehören deinem Konto.",
                "That account could give itself access at any time. Copy Klarix's files here instead of moving them: only the copies belong to your account."),
            DataFolderProtection.ForeignKind.Unreadable => T(
                $"Klarix kann {(refusal.AboutFolder ? "den Ordner" : entry)} nicht prüfen. Ursache: {refusal.Found.Cause ?? "Der Besitzer ist nicht feststellbar."}",
                $"Klarix cannot check {(refusal.AboutFolder ? "the folder" : entry)}. Cause: {refusal.Found.Cause ?? "The owner cannot be determined."}"),
            DataFolderProtection.ForeignKind.DriveRoot => T(
                "Das ist die oberste Ebene eines Laufwerks. Dort legt auch Windows eigene Dateien ab, deshalb kann Klarix sie nicht für sich allein schützen. Nimm einen Unterordner.",
                "This is the top level of a drive. Windows keeps files of its own there, so Klarix cannot protect it for itself alone. Use a subfolder."),
            _ => throw new ArgumentOutOfRangeException(nameof(refusal)),
        };
        return folder + Environment.NewLine + reason;
    }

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
        // Copying or moving both work: the keys are bound to the Windows account, not to the folder
        HostErrorCode.DataFolderNotOwn => T(
            """
            Klarix wurde nicht gestartet und hat in diesem Ordner nichts verändert.

            Lege einen eigenen, leeren Ordner nur für Klarix an, trage ihn in der Umgebungsvariable KLARIX_DESKTOP_DATA_DIR ein und starte Klarix neu.

            Liegen im bisherigen Ordner schon Daten von Klarix, nimm sie mit:
            1. Beende Klarix, falls es noch läuft.
            2. Verschiebe alles von Klarix zusammen in den neuen Ordner: alle Dateien, deren Name mit „klarix.db“ beginnt, dazu klarix-database.json, klarix.lock, program.json, port.json und window.json sowie die Ordner keys, backups, logs und webview. Fremde Dateien, auch solche in diesen Ordnern, bleiben zurück.
            3. Trage den neuen Ordner in KLARIX_DESKTOP_DATA_DIR ein und starte Klarix.

            Vergiss den Ordner keys nicht: Ohne ihn sind gespeicherte Bank-PINs nicht mehr lesbar. Bleib bei demselben Windows-Konto, denn nur damit lassen sich die Schlüssel öffnen.
            """,
            """
            Klarix was not started and has changed nothing in this folder.

            Create an empty folder of its own for Klarix, enter it in the environment variable KLARIX_DESKTOP_DATA_DIR and start Klarix again.

            If the previous folder already holds data from Klarix, take it with you:
            1. Close Klarix if it is still running.
            2. Move everything of Klarix's together into the new folder: all files whose name begins with "klarix.db", also klarix-database.json, klarix.lock, program.json, port.json and window.json, and the folders keys, backups, logs and webview. Files that are not Klarix's stay behind, also those inside these folders.
            3. Enter the new folder in KLARIX_DESKTOP_DATA_DIR and start Klarix.

            Do not forget the folder keys: without it, stored bank PINs can no longer be read. Stay with the same Windows account, because only that account can open the keys.
            """),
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
