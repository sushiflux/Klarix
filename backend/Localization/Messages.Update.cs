using Klarix.Api.Versioning;

namespace Klarix.Api.Localization;

public static partial class Messages
{
    // The update check and the one-click update for administrators.
    public static class Update
    {
        // ── The check of the release source ───────────────────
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

        // ── POST /api/updates/install ─────────────────────────
        public static readonly Msg PlatformManual = new(
            "Auf dieser Plattform wird das Update nicht von Klarix installiert. Folge den Schritten im Update-Fenster.",
            "On this platform Klarix does not install the update itself. Follow the steps in the update window.");
        public static readonly Msg UpdaterNoHeartbeat = new(
            "Der Updater antwortet nicht: seit mehr als 90 Sekunden kein Lebenszeichen. Prüfe mit `docker compose ps`, ob der Dienst „updater“ läuft.",
            "The updater is not responding: no sign of life for more than 90 seconds. Check with `docker compose ps` that the service \"updater\" is running.");
        // The operating system refuses the app's user the exchange folder (or its files). The updater itself may be running
        // fine: the folder is handed to the updater's user at its start, so a different PUID/PGID locks the app out.
        public static readonly Msg UpdaterFolderDenied = new(
            "Klarix darf den Austauschordner des Updaters nicht lesen (Zugriff verweigert). Der Updater läuft möglicherweise einwandfrei. Meist haben Klarix und der Updater unterschiedliche PUID oder PGID: beide Werte kommen aus der .env und müssen für beide Dienste gleich sein. Prüfe sie dort und starte beide Dienste neu: `docker compose up -d`.",
            "Klarix is not allowed to read the updater's exchange folder (access denied). The updater may be running fine. Usually Klarix and the updater have a different PUID or PGID: both values come from the .env file and must be the same for both services. Check them there and restart both services: `docker compose up -d`.");
        // {0} is the reason (an updater error text or NotReadyUnknown).
        public static readonly Msg UpdaterNotReady = new(
            "Der Updater ist nicht bereit: {0}",
            "The updater is not ready: {0}");
        public static readonly Msg NotReadyUnknown = new(
            "Er nennt keinen Grund.",
            "It gives no reason.");
        // {0} is the version of the updater.
        public static readonly Msg UpdaterOutdated = new(
            "Der Updater ({0}) spricht ein anderes Protokoll als diese Klarix-Version. Aktualisiere ihn zuerst: `docker compose pull updater && docker compose up -d updater`.",
            "The updater ({0}) speaks a different protocol than this Klarix version. Update it first: `docker compose pull updater && docker compose up -d updater`.");
        public static readonly Msg UpdaterVersionUnknown = new(
            "Version unbekannt",
            "version unknown");
        public static readonly Msg NotAvailable = new(
            "Es liegt kein aktuelles Update vor. Suche zuerst erneut nach Updates.",
            "There is no current update. Check for updates first.");
        // {0} is the chosen version, {1} the current offer.
        public static readonly Msg TargetMismatch = new(
            "Die gewählte Version ({0}) ist nicht mehr das aktuelle Angebot ({1}). Suche erneut nach Updates.",
            "The chosen version ({0}) is no longer the current offer ({1}). Check for updates again.");
        public static readonly Msg Busy = new(
            "Ein Update läuft bereits oder wartet auf den Updater.",
            "An update is already running or waiting for the updater.");
        public static readonly Msg RunningWorkOne = new(
            "Eine Bankabfrage läuft gerade. Beim Aktualisieren wird sie abgebrochen.",
            "A bank sync is running. Updating cancels it.");
        public static readonly Msg RunningWorkMany = new(
            "{0} Bankabfragen laufen gerade. Beim Aktualisieren werden sie abgebrochen.",
            "{0} bank syncs are running. Updating cancels them.");
        // {0} is the error id.
        public static readonly Msg RequestFailed = new(
            "Die Update-Anfrage konnte nicht an den Updater übergeben werden (Fehler-ID {0}). Die Einzelheiten stehen im Server-Log.",
            "The update request could not be handed to the updater (error ID {0}). The details are in the server log.");
        public static readonly Msg UpdaterNotResponding = new(
            "Der Updater hat die Anfrage nicht innerhalb von 60 Sekunden übernommen. Prüfe mit `docker compose logs updater`.",
            "The updater did not take over the request within 60 seconds. Check with `docker compose logs updater`.");

        public static readonly Msg RunLogNotFound = new(
            "Zu diesem Update-Lauf gibt es kein Protokoll.",
            "There is no log for this update run.");

        // Field texts of the install request and of the settings.
        public static readonly Msg TargetVersionInvalid = new(
            "Die Zielversion muss eine Version wie v2026.12.3 oder v2026.12.12.0.88 sein.",
            "The target version must be a version such as v2026.12.3 or v2026.12.12.0.88.");
        public static readonly Msg ConfirmNotBoolean = new(
            "Der Wert muss true oder false sein.",
            "The value must be true or false.");
        public static readonly Msg FrequencyInvalid = new(
            "Die Häufigkeit muss start, daily, weekly oder manual sein.",
            "The frequency must be start, daily, weekly or manual.");

        // Shown for the code of an updater that this version does not know (a newer updater). {0} is the code.
        public static readonly Msg RunFailedGeneric = new(
            "Das Update ist fehlgeschlagen ({0}). Einzelheiten stehen im Protokoll des Updaters.",
            "The update failed ({0}). The details are in the updater's log.");

        // ── What the updater reports (run.error.code + params) ─
        // The updater never writes a sentence; the app maps its code to one of these texts. Placeholders
        // are the params in the order the updater writes them.
        public static class UpdaterErrors
        {
            public static readonly Msg RequestInvalid = new(
                "Die Update-Anfrage ist ungültig ({0}). Es wurde nichts verändert.",
                "The update request is invalid ({0}). Nothing was changed.");
            public static readonly Msg RequestReplayed = new(
                "Diese Update-Anfrage wurde schon einmal verarbeitet. Es wurde nichts verändert.",
                "This update request was already processed. Nothing was changed.");
            public static readonly Msg RequestExpired = new(
                "Die Update-Anfrage ist zu alt oder ihre Uhrzeit weicht stark ab. Prüfe die Uhr des Servers. Es wurde nichts verändert.",
                "The update request is too old or its time differs a lot. Check the server clock. Nothing was changed.");
            public static readonly Msg FromMismatch = new(
                "Die Anfrage nennt die Version {0}, der Container läuft aber mit {1}. Es wurde nichts verändert.",
                "The request names version {0}, but the container runs {1}. Nothing was changed.");
            public static readonly Msg TargetNotOffered = new(
                "Die Version {0} steht nicht in der Liste der veröffentlichten Releases. Es wurde nichts verändert.",
                "Version {0} is not in the list of published releases. Nothing was changed.");
            public static readonly Msg TargetOutdated = new(
                "Inzwischen gibt es eine neuere Version ({1}) als {0}. Suche erneut nach Updates. Es wurde nichts verändert.",
                "A newer version ({1}) than {0} exists meanwhile. Check for updates again. Nothing was changed.");
            public static readonly Msg Downgrade = new(
                "Version {0} ist nicht neuer als {1}. Klarix wechselt nie auf eine ältere Version. Es wurde nichts verändert.",
                "Version {0} is not newer than {1}. Klarix never switches to an older version. Nothing was changed.");
            public static readonly Msg ChannelMismatch = new(
                "Die Version gehört zum Kanal {0}, diese Installation folgt dem Kanal {1}. Es wurde nichts verändert.",
                "The version belongs to channel {0}, this installation follows channel {1}. Nothing was changed.");
            public static readonly Msg ImagePinned = new(
                "Der Container nutzt ein festes Versions-Tag ({0}). Für Updates per Klick muss die Compose-Datei latest, beta oder nightly verwenden. Es wurde nichts verändert.",
                "The container uses a fixed version tag ({0}). One-click updates need the Compose file to use latest, beta or nightly. Nothing was changed.");
            public static readonly Msg ProjectMismatch = new(
                "Der eingebundene Projektordner gehört nicht zum laufenden Compose-Projekt. Es wurde nichts verändert.",
                "The mounted project folder does not belong to the running Compose project. Nothing was changed.");
            public static readonly Msg MountsDiffer = new(
                "Der Bind-Mount {0} würde im Updater anders aufgelöst als im laufenden Container und der Container bekäme leere Daten. Nutze benannte Volumes oder absolute Pfade. Es wurde nichts verändert.",
                "The bind mount {0} would resolve differently inside the updater than in the running container and the container would get empty data. Use named volumes or absolute paths. Nothing was changed.");
            public static readonly Msg RebootPending = new(
                "Auf dem Server steht ein Neustart aus. Starte ihn neu und versuche es dann erneut. Es wurde nichts verändert.",
                "A reboot is pending on the server. Reboot it and try again. Nothing was changed.");
            public static readonly Msg DockerUnreachable = new(
                "Docker ist für den Updater nicht erreichbar ({0}). Es wurde nichts verändert.",
                "Docker is not reachable for the updater ({0}). Nothing was changed.");
            public static readonly Msg SourceFailed = new(
                "Die Liste der Releases konnte nicht geladen werden ({0}). Es wurde nichts verändert.",
                "The list of releases could not be loaded ({0}). Nothing was changed.");
            public static readonly Msg PullFailed = new(
                "Das Image {0} konnte nicht geladen werden ({1}). Es wurde nichts verändert.",
                "The image {0} could not be pulled ({1}). Nothing was changed.");
            public static readonly Msg ImageUnverified = new(
                "Das geladene Image passt nicht zur gewünschten Version ({0}). Es wurde nichts verändert.",
                "The pulled image does not match the requested version ({0}). Nothing was changed.");
            public static readonly Msg DbUnreachable = new(
                "Die Datenbank ist für den Updater nicht erreichbar ({0}). Es wurde nichts verändert.",
                "The database is not reachable for the updater ({0}). Nothing was changed.");
            public static readonly Msg PgVersion = new(
                "Der Datenbankserver (PostgreSQL {0}) ist neuer als die Sicherungswerkzeuge des Updaters ({1}). Aktualisiere den Updater. Es wurde nichts verändert.",
                "The database server (PostgreSQL {0}) is newer than the updater's backup tools ({1}). Update the updater. Nothing was changed.");
            public static readonly Msg DbPrivileges = new(
                "Der Datenbankbenutzer {0} darf keine Datenbanken anlegen; das braucht die Rücksicherung. Es wurde nichts verändert.",
                "The database user {0} may not create databases, which the restore needs. Nothing was changed.");
            // Without a location (an updater from before the third param existed): the backup directory, as it was.
            public static readonly Msg DiskSpace = new(
                "Zu wenig Platz für die Sicherung: {0} MB nötig, {1} MB frei. Es wurde nichts verändert.",
                "Not enough space for the backup: {0} MB needed, {1} MB free. Nothing was changed.");
            // Params: needed MB, free MB, location (backups | database_volume | data_volume). The text is picked by the location.
            // database_volume comes from updaters of protocol 1 (PostgreSQL), data_volume from protocol 2 (SQLite).
            public static readonly Msg DiskSpaceBackups = new(
                "Zu wenig Platz im Sicherungsordner: {0} MB nötig, {1} MB frei. Schaffe dort Platz und versuche es erneut. Es wurde nichts verändert.",
                "Not enough space in the backup folder: {0} MB needed, {1} MB free. Free up space there and try again. Nothing was changed.");
            public static readonly Msg DiskSpaceDatabaseVolume = new(
                "Zu wenig Platz im Datenspeicher der Datenbank (PostgreSQL): {0} MB nötig, {1} MB frei. Die Prüfkopie der Sicherung wird dort angelegt. Schaffe Platz oder vergrößere das Volume und versuche es erneut. Es wurde nichts verändert.",
                "Not enough space in the database's data volume (PostgreSQL): {0} MB needed, {1} MB free. The verification copy of the backup is restored there. Free up space or enlarge the volume and try again. Nothing was changed.");
            // Param: location (backups | database_volume | data_volume). The cause is in the detail of the error.
            public static readonly Msg DiskSpaceDataVolume = new(
                "Zu wenig Platz im Datenordner von Klarix: {0} MB nötig, {1} MB frei. Dort entsteht beim Zurücksetzen eine Kopie der Datenbank. Schaffe Platz und versuche es erneut. Es wurde nichts verändert.",
                "Not enough space in Klarix's data folder: {0} MB needed, {1} MB free. A copy of the database is placed there when an update is rolled back. Free up space and try again. Nothing was changed.");
            public static readonly Msg DiskUnmeasurable = new(
                "Der freie Platz konnte nicht gemessen werden. Aus Vorsicht wurde nichts verändert; die Ursache steht in den Einzelheiten.",
                "The free space could not be measured. To be safe nothing was changed; the cause is in the details.");
            public static readonly Msg DiskUnmeasurableBackups = new(
                "Der freie Platz im Sicherungsordner konnte nicht gemessen werden. Aus Vorsicht wurde nichts verändert; die Ursache steht in den Einzelheiten.",
                "The free space in the backup folder could not be measured. To be safe nothing was changed; the cause is in the details.");
            public static readonly Msg DiskUnmeasurableDatabaseVolume = new(
                "Der freie Platz im Datenspeicher der Datenbank (PostgreSQL) konnte nicht gemessen werden. Aus Vorsicht wurde nichts verändert; die Ursache steht in den Einzelheiten.",
                "The free space in the database's data volume (PostgreSQL) could not be measured. To be safe nothing was changed; the cause is in the details.");
            public static readonly Msg DiskUnmeasurableDataVolume = new(
                "Der freie Platz im Datenordner von Klarix konnte nicht gemessen werden. Aus Vorsicht wurde nichts verändert; die Ursache steht in den Einzelheiten.",
                "The free space in Klarix's data folder could not be measured. To be safe nothing was changed; the cause is in the details.");
            public static readonly Msg BackupFailed = new(
                "Die Datensicherung ist fehlgeschlagen ({0}). Klarix läuft wieder mit der alten Version, die Daten sind unverändert.",
                "The backup failed ({0}). Klarix runs again with the old version, the data is unchanged.");
            public static readonly Msg BackupVerifyFailed = new(
                "Die Datensicherung konnte nicht vollständig geprüft werden ({0}). Klarix läuft wieder mit der alten Version, die Daten sind unverändert.",
                "The backup could not be verified completely ({0}). Klarix runs again with the old version, the data is unchanged.");
            public static readonly Msg StartFailed = new(
                "Die neue Version ließ sich nicht starten ({0}). Die alte Version und ihre Daten wurden wiederhergestellt.",
                "The new version could not be started ({0}). The old version and its data were restored.");
            public static readonly Msg HealthTimeout = new(
                "Die neue Version war nach {0} Sekunden nicht gesund. Die alte Version und ihre Daten wurden wiederhergestellt.",
                "The new version was not healthy after {0} seconds. The old version and its data were restored.");
            public static readonly Msg VersionMismatch = new(
                "Der neue Container meldet die Version {1} statt {0}. Die alte Version und ihre Daten wurden wiederhergestellt.",
                "The new container reports version {1} instead of {0}. The old version and its data were restored.");
            public static readonly Msg RollbackFailed = new(
                "Die Wiederherstellung ist fehlgeschlagen ({0}). Klarix braucht deine Hilfe: die genauen Schritte stehen im Protokoll des Updaters.",
                "The rollback failed ({0}). Klarix needs your help: the exact steps are in the updater's log.");
            public static readonly Msg Interrupted = new(
                "Der Updater wurde mitten im Update neu gestartet. Er hat den Zustand vor dem Update wiederhergestellt.",
                "The updater was restarted in the middle of the update. It restored the state from before the update.");
            // {0}: installation_changed (Klarix was changed by hand since) or stale_run (the new version ran unsupervised too long).
            public static readonly Msg RecoverySkipped = new(
                "Der Updater wurde mitten im Update gestoppt und hat beim Neustart nichts zurückgesetzt, weil Klarix inzwischen von Hand geändert wurde oder zu lange weiterlief ({0}). Klarix läuft so, wie es jetzt eingerichtet ist. Was vom Update übrig ist und wie du es entfernst, steht im Protokoll des Updaters.",
                "The updater was stopped in the middle of the update and reset nothing when it started again, because Klarix had been changed by hand in the meantime or kept running for too long ({0}). Klarix runs as it is set up now. What is left of the update and how to remove it is in the updater's log.");
            public static readonly Msg Busy = new(
                "Der Updater führt gerade ein anderes Update aus.",
                "The updater is running another update.");
            public static readonly Msg NotResponding = new(
                "Der Updater antwortet nicht.",
                "The updater is not responding.");
        }

        // Code of the updater -> its text. Built from the fields above, so a code and its text cannot drift apart.
        private static readonly Dictionary<string, Msg> UpdaterTexts = new(StringComparer.Ordinal)
        {
            ["updater.request_invalid"] = UpdaterErrors.RequestInvalid,
            ["updater.request_replayed"] = UpdaterErrors.RequestReplayed,
            ["updater.request_expired"] = UpdaterErrors.RequestExpired,
            ["updater.from_mismatch"] = UpdaterErrors.FromMismatch,
            ["updater.target_not_offered"] = UpdaterErrors.TargetNotOffered,
            ["updater.target_outdated"] = UpdaterErrors.TargetOutdated,
            ["updater.downgrade"] = UpdaterErrors.Downgrade,
            ["updater.channel_mismatch"] = UpdaterErrors.ChannelMismatch,
            ["updater.image_pinned"] = UpdaterErrors.ImagePinned,
            ["updater.project_mismatch"] = UpdaterErrors.ProjectMismatch,
            ["updater.mounts_differ"] = UpdaterErrors.MountsDiffer,
            ["updater.reboot_pending"] = UpdaterErrors.RebootPending,
            ["updater.docker_unreachable"] = UpdaterErrors.DockerUnreachable,
            ["updater.source_failed"] = UpdaterErrors.SourceFailed,
            ["updater.pull_failed"] = UpdaterErrors.PullFailed,
            ["updater.image_unverified"] = UpdaterErrors.ImageUnverified,
            ["updater.db_unreachable"] = UpdaterErrors.DbUnreachable,
            ["updater.pg_version"] = UpdaterErrors.PgVersion,
            ["updater.db_privileges"] = UpdaterErrors.DbPrivileges,
            ["updater.disk_space"] = UpdaterErrors.DiskSpace,
            ["updater.backup_failed"] = UpdaterErrors.BackupFailed,
            ["updater.backup_verify_failed"] = UpdaterErrors.BackupVerifyFailed,
            ["updater.start_failed"] = UpdaterErrors.StartFailed,
            ["updater.health_timeout"] = UpdaterErrors.HealthTimeout,
            ["updater.version_mismatch"] = UpdaterErrors.VersionMismatch,
            ["updater.rollback_failed"] = UpdaterErrors.RollbackFailed,
            ["updater.interrupted"] = UpdaterErrors.Interrupted,
            ["updater.recovery_skipped"] = UpdaterErrors.RecoverySkipped,
            ["updater.busy"] = UpdaterErrors.Busy,
            ["updater.not_responding"] = UpdaterErrors.NotResponding,
            ["updater.disk_unmeasurable"] = UpdaterErrors.DiskUnmeasurable,
        };

        // The codes this version has a text for (the catalogue test checks them against the protocol's list).
        public static IReadOnlyCollection<string> KnownUpdaterCodes => UpdaterTexts.Keys;

        // The text for an error of the updater. `args` are the params of the updater's status file: they are
        // padded with "?" up to what the texts can use, so a short or empty list never breaks the formatting.
        // A code this version does not know gets the generic text with the code in it.
        public static Msg ForUpdaterError(string code, IReadOnlyList<string>? args)
        {
            if (!UpdaterTexts.TryGetValue(code, out var message)) return RunFailedGeneric.With(code);
            var values = new object?[Math.Max(3, args?.Count ?? 0)];
            for (var i = 0; i < values.Length; i++) values[i] = args is not null && i < args.Count ? args[i] : "?";
            return ByLocation(code, args) ?? message.With(values);
        }

        // Two codes have a text per location. A missing or unknown location keeps the general text (a code of an
        // older updater, or a location a newer one added).
        private static Msg? ByLocation(string code, IReadOnlyList<string>? args)
        {
            string? Location(int index) => args is not null && index < args.Count ? args[index] : null;

            if (code == "updater.disk_space")
            {
                var text = Location(2) switch
                {
                    UpdateProtocol.DiskLocations.Backups => UpdaterErrors.DiskSpaceBackups,
                    UpdateProtocol.DiskLocations.DatabaseVolume => UpdaterErrors.DiskSpaceDatabaseVolume,
                    UpdateProtocol.DiskLocations.DataVolume => UpdaterErrors.DiskSpaceDataVolume,
                    _ => null,
                };
                return text?.With(Location(0) ?? "?", Location(1) ?? "?");
            }
            if (code == "updater.disk_unmeasurable")
                return Location(0) switch
                {
                    UpdateProtocol.DiskLocations.Backups => UpdaterErrors.DiskUnmeasurableBackups,
                    UpdateProtocol.DiskLocations.DatabaseVolume => UpdaterErrors.DiskUnmeasurableDatabaseVolume,
                    UpdateProtocol.DiskLocations.DataVolume => UpdaterErrors.DiskUnmeasurableDataVolume,
                    _ => null,
                };
            return null;
        }
    }
}
