namespace Klarix.Api.Localization;

public static partial class Messages
{
    // Updates of the Windows program: what the program itself downloads and installs (the Docker updater has its own texts
    // in Messages.Update). The channels are Nightly and Release.
    public static class UpdateDesktop
    {
        // ── The copy cannot update itself ──────────────────────
        public static readonly Msg NotSupportedDev = new(
            "Das ist eine Entwicklungsversion. Sie bekommt keine Updates.",
            "This is a development build. It does not receive updates.");
        public static readonly Msg NotSupportedNotInstalled = new(
            "Diese Kopie wurde nicht mit dem Setup installiert und kann sich nicht selbst aktualisieren.",
            "This copy was not installed with the setup and cannot update itself.");

        // ── A download that failed (shown in the update state, with the error id and the technical details) ──
        // {0} is the version, {1} the error id.
        public static readonly Msg DownloadFailed = new(
            "Das Update {0} konnte nicht geladen werden (Fehler-ID {1}). Die Ursache steht in den technischen Details und im Protokoll des Programms.",
            "The update {0} could not be downloaded (error ID {1}). The cause is in the technical details and in the program's log.");
        public static readonly Msg ChecksumFailed = new(
            "Das geladene Update {0} besteht die Prüfung nicht (Prüfsumme oder Größe stimmen nicht mit der Veröffentlichung überein) und wird nicht verwendet (Fehler-ID {1}).",
            "The downloaded update {0} fails verification (checksum or size do not match the release) and is not used (error ID {1}).");
        public static readonly Msg NoPackage = new(
            "Zum Update {0} gibt es kein Paket für das Windows-Programm (Fehler-ID {1}).",
            "There is no package of the Windows program for the update {0} (error ID {1}).");
        public static readonly Msg DowngradeRefused = new(
            "Das Update {0} ist nicht neuer als die installierte Version und wird nicht installiert (Fehler-ID {1}).",
            "The update {0} is not newer than the installed version and is not installed (error ID {1}).");

        // ── The requests of the admin (POST download / restart, PUT apply-on-exit) ──
        public static readonly Msg InProgress = new(
            "Ein Update wird gerade geladen oder installiert. Warte, bis es fertig ist.",
            "An update is being downloaded or installed right now. Wait until it is done.");
        public static readonly Msg NothingToInstall = new(
            "Es ist kein Update geladen, das installiert werden kann.",
            "No update has been downloaded that could be installed.");
        public static readonly Msg NothingToRetry = new(
            "Es gibt keinen fehlgeschlagenen Download, den man wiederholen könnte.",
            "There is no failed download to retry.");
        // {0} is the reason from the backup, {1} the error id.
        public static readonly Msg BackupFailed = new(
            "Vor dem Update konnte keine Datensicherung angelegt werden. Es wurde nichts installiert. {0} (Fehler-ID {1})",
            "No backup could be made before the update. Nothing was installed. {0} (error ID {1})");
        public static readonly Msg RunningWorkOne = new(
            "Eine Bankabfrage läuft gerade. Beim Installieren wird sie abgebrochen.",
            "A bank sync is running. Installing cancels it.");
        public static readonly Msg RunningWorkMany = new(
            "{0} Bankabfragen laufen gerade. Beim Installieren werden sie abgebrochen.",
            "{0} bank syncs are running. Installing cancels them.");
        // {0} is the error id.
        public static readonly Msg ApplyFailed = new(
            "Das Programm konnte das Update nicht starten (Fehler-ID {0}). Es wurde nichts installiert. Die Ursache steht im Protokoll des Programms.",
            "The program could not start the update (error ID {0}). Nothing was installed. The cause is in the program's log.");
        public static readonly Msg EnabledNotBoolean = new(
            "„enabled“ muss true oder false sein.",
            "\"enabled\" must be true or false.");
    }
}
