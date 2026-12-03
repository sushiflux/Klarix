using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Run;

// Plan D5.11: at every start, before any request is read. Only one updater process runs per installation,
// so a lock found at start belongs to a process that died in the middle of a run. What happens depends on
// how far that run got (the phase in its rollback record):
//   no record / stopping..verified : the database was never touched -> old container started again
//   starting / started             : if the new version runs healthily it is kept (cleanup, succeeded),
//                                    otherwise the full rollback incl. database swap
//   cleanup                        : the update had succeeded; cleanup is finished
// The run ends "interrupted" (or "rollback_failed"), so the app shows what happened.
//
// A graceful stop of the updater (SIGTERM) leaves the same state as a kill: the lock stays, both for a stop
// during a run and for a stop during this recovery, so the next start always finds the run again.
//
// Before any of that, the installation must still be the one the run left behind (InstallationCheck). The run may
// be days old: the operator stopped the updater and updated by hand. Then nothing is touched (HandOffAsync): the run
// ends "interrupted" with updater.recovery_skipped, the log lists the leftovers and how to remove them, and the lock
// goes. The same hand-off replaces the database swap of a run whose last record is older than SwapOnlyWithin.
public sealed class Recovery(UpdaterServices s)
{
    public const string InstallationChanged = "installation_changed";
    public const string StaleRun = "stale_run";

    // See the "stale" decision in RunAsync.
    public static readonly TimeSpan SwapOnlyWithin = TimeSpan.FromHours(1);

    public async Task RunAsync(CancellationToken ct = default)
    {
        var o = s.Options;
        var adopted = false;
        if (!s.Fs.FileExists(o.LockPath))
        {
            if (!AdoptOrphanedRun()) return;
            adopted = true;
        }

        var lockText = s.Fs.ReadAllTextOrNull(o.LockPath, 4096) ?? "";
        var runId = lockText.Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault();
        if (!IsRequestId(runId))
        {
            s.Log.Warn("Eine Sperrdatei ohne gültige Lauf-Id wurde entfernt.");
            s.Fs.DeleteFile(o.LockPath);
            return;
        }

        s.Log.BeginRun(runId!);
        var stopped = false;
        try
        {
            if (adopted)
                s.Log.Warn($"Der Lauf {runId} war noch als laufend vermerkt, hatte aber keine Sperre mehr; er wird wie ein unterbrochener Lauf behandelt.");
            s.Log.Warn($"Der Updater wurde während des Updates {runId} neu gestartet. Wiederherstellung startet.");
            var status = LoadStatus(runId!);
            var rollback = RollbackStore.Read(s.Fs, o, runId!, out var problem);
            if (rollback is null && problem is not null and not RollbackStore.LegacySchema)
                s.Log.Error($"Die Rücksicherungsdaten des Laufs sind unlesbar ({problem}).");

            if (status is not null && status.IsFinished)
            {
                // The run had already ended; only the lock was left behind.
                s.Log.Info($"Der Lauf war bereits beendet ({status.State}).");
                return;
            }

            if (problem == RollbackStore.LegacySchema)
            {
                LegacyHandOff(runId!, status);
                return;
            }

            var cause = StepFailure.WithDetail(Codes.Interrupted, $"The updater stopped during phase '{rollback?.Phase ?? "before stop"}'.");
            if (rollback is null)
            {
                s.Log.Info("Die App war noch nicht angehalten; es wurde nichts verändert.");
                Finish(status, RunStates.Interrupted, cause);
                return;
            }

            if (status is null)
            {
                status = new RunStatus(runId!, rollback.FromVersion, rollback.TargetVersion, rollback.StartedAt);
            }

            // A helper container the stopped updater left behind may still copy or restore (it outlives its docker client):
            // it finishes, or is removed, before the state of the files is judged.
            try { await s.Data.SettleLeftoverHelperAsync(rollback.Project, ct).ConfigureAwait(false); }
            catch (DatabaseException ex)
            {
                s.Log.Error($"Ein übrig gebliebener Hilfscontainer konnte nicht abgewartet werden ({ex.Reason}); die Wiederherstellung ändert nichts.");
                if (ex.Detail is { Length: > 0 } detail) s.Log.Block("Technische Einzelheiten:", detail);
                Finish(status, RunStates.RollbackFailed, Rollback.FailureFor(s, rollback, cause, databaseRestored: false, "database:" + ex.Reason));
                return;
            }

            // Only an installation that is still the one this run left behind is recovered (InstallationCheck). Checked
            // before anything is touched, the backup folder included.
            InstallationCheck.Result found;
            try { found = await new InstallationCheck(s).InspectAsync(rollback, ct).ConfigureAwait(false); }
            catch (DockerException ex)
            {
                // Without Docker none of the ways below could finish either; nothing is touched and the operator gets the steps.
                s.Log.Error($"Docker ist nicht erreichbar ({ex.Reason}); der Zustand der Installation ist nicht prüfbar, die Wiederherstellung ändert nichts.");
                Finish(status, RunStates.RollbackFailed, Rollback.FailureFor(s, rollback, cause, databaseRestored: false, "docker:" + ex.Reason));
                return;
            }
            if (found.Change is { } change)
            {
                await HandOffAsync(rollback, status, InstallationChanged, change, ct).ConfigureAwait(false);
                return;
            }
            // The restore below is only sound while the new version ran no longer than its health window: it moves what
            // that version wrote into klarix.db.failed-*, which the next successful update deletes. A run whose last record
            // is older than this may have had users on the new version for hours or days (the updater was stopped, the app
            // was not), so it is handed to the operator instead. A kill, a stop and restart or a host reboot recover well
            // within it.
            // A missing app container (killed in the middle of a recreate) is recovered as before: nothing could write.
            var stale = RollbackPhases.DatabaseMayHaveChanged(rollback.Phase) && found.AppContainers > 0
                        && s.Clock.UtcNow - found.LastRecord > SwapOnlyWithin;

            // The backup folder may hold a half-written copy or a copy without its checksum of this run. (Not for a stale
            // run, which may be handed off below: its backup was verified before the new version started, nothing to repair.)
            if (!stale) await new BackupRepair(s).RunAsync(rollback, ct).ConfigureAwait(false);

            if (rollback.Phase == RollbackPhases.Cleanup)
            {
                status.Begin(StepIds.Cleanup, s.Clock.UtcNow);
                await new Cleanup(s).RunAsync(rollback, ct).ConfigureAwait(false);
                status.Done(StepIds.Cleanup, s.Clock.UtcNow);
                status.AppOffline = false;
                Finish(status, RunStates.Succeeded, null);
                return;
            }

            if (!RollbackPhases.DatabaseMayHaveChanged(rollback.Phase))
            {
                var ok = await new Rollback(s).RestartOldAsync(rollback, status, ct).ConfigureAwait(false);
                Finish(status, ok ? RunStates.Interrupted : RunStates.RollbackFailed,
                    ok ? cause : Rollback.FailureFor(s, rollback, cause, databaseRestored: false));
                return;
            }

            // Starting or started: keep the new version only when it runs healthily.
            if (rollback.NewImageId is not null)
            {
                try
                {
                    s.Log.Info($"Prüfe, ob {rollback.TargetVersion} gesund läuft ...");
                    await s.Health.WaitHealthyAsync(rollback.Project,
                        new HealthWatcher.Expectation(rollback.NewImageId, rollback.TargetVersion, rollback.TargetChannel),
                        o.HealthTimeout, s.Log.Info, ct).ConfigureAwait(false);
                    s.Log.Info($"{rollback.TargetVersion} läuft gesund; das Update wird abgeschlossen.");
                    status.Begin(StepIds.Cleanup, s.Clock.UtcNow);
                    await new Cleanup(s).RunAsync(rollback, ct).ConfigureAwait(false);
                    status.Done(StepIds.Cleanup, s.Clock.UtcNow);
                    status.AppOffline = false;
                    Finish(status, RunStates.Succeeded, null);
                    return;
                }
                catch (StepFailure f)
                {
                    if (stale)
                    {
                        s.Log.Warn($"{rollback.TargetVersion} läuft nicht gesund ({f.Code}).");
                        await HandOffAsync(rollback, status, StaleRun,
                            $"Der letzte Schritt dieses Laufs liegt mehr als {SwapOnlyWithin.TotalHours:0} Stunde(n) zurück ({InstallationCheck.Format(found.LastRecord)}); " +
                            "die neue Version kann seitdem benutzt worden sein. Ein Zurücktauschen der Datenbank würde alles seitdem Geschriebene verdrängen.",
                            ct).ConfigureAwait(false);
                        return;
                    }
                    s.Log.Warn($"{rollback.TargetVersion} läuft nicht gesund ({f.Code}); Rücksicherung.");
                }
            }
            else if (stale)
            {
                await HandOffAsync(rollback, status, StaleRun,
                    $"Der letzte Schritt dieses Laufs liegt mehr als {SwapOnlyWithin.TotalHours:0} Stunde(n) zurück ({InstallationCheck.Format(found.LastRecord)}).",
                    ct).ConfigureAwait(false);
                return;
            }
            var result = await new Rollback(s).RunAsync(rollback, status, cause, ct).ConfigureAwait(false);
            Finish(status, result.Ok ? RunStates.Interrupted : RunStates.RollbackFailed, result.Ok ? cause : result.Failure);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stopped in the middle of the recovery: the lock stays, the next start recovers the run again (every
            // part of the way is safe to repeat: restart of the old container, the database swap, the cleanup).
            stopped = true;
            s.Log.Warn("Der Updater wurde während der Wiederherstellung gestoppt; die Sperre bleibt, beim nächsten Start beginnt die Wiederherstellung erneut.");
            throw;
        }
        finally
        {
            if (!stopped)
            {
                s.Fs.DeleteFile(o.LockPath);
                s.Log.Info("Wiederherstellung beendet; die Sperre ist aufgehoben.");
            }
            s.Log.EndRun();
        }
    }

    // Defence in depth: a run whose own record still says "running" although no lock exists. Every run takes the
    // lock before its first status and releases it only once the run has finished, so such a record was left by
    // an updater that released the lock without finishing the run (an updater build that released the lock on a
    // graceful stop did exactly that). Without this the run stays "running" for ever and the app
    // answers every install with update.busy. The lock is taken for that run again, so the recovery below (and a
    // stop in the middle of it) treats it exactly like a killed run.
    //
    // Only the NEWEST run record is considered (same order as Retention): an older run that a later run superseded
    // no longer describes the installation, its images and rollback copy must never be acted on. Only /state is
    // read, which is private to the updater; /update/status.json is shared with the app and not trusted here.
    private bool AdoptOrphanedRun()
    {
        var o = s.Options;
        (string Id, DateTime StartedAt, string? State)? newest = null;
        try
        {
            foreach (var dir in s.Fs.ListDirectories(o.RunsDir))
            {
                var id = Path.GetFileName(dir);
                if (!IsRequestId(id)) continue;
                var file = s.Status.ReadRunStatus(id);
                var started = file?.StartedAt ?? s.Fs.LastWriteUtc(dir);
                if (newest is not { } n || started > n.StartedAt || (started == n.StartedAt && string.CompareOrdinal(id, n.Id) < 0))
                    newest = (id, started, file?.State);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            s.Log.Warn("Die Ablage der Läufe ist nicht lesbar: " + ex.Message);
            return false;
        }
        if (newest is not { State: RunStates.Running } run) return false;

        return s.Fs.TryCreateNew(o.LockPath, Encoding.UTF8.GetBytes(run.Id + "\n" + FormatTimestamp(s.Clock.UtcNow) + "\n"));
    }

    // Hands an interrupted run to the operator without touching anything: no database file restored, moved or deleted, no
    // app container started, stopped or recreated, no image or tag changed or removed, no backup file changed or deleted.
    // (The list of leftovers in the data folder is read by a read-only "db inspect" helper.)
    // The log says what was found, what was left in place and how to remove it by hand; the run ends "interrupted" with
    // updater.recovery_skipped, and the lock is released by the caller, so the next update can run.
    private async Task HandOffAsync(RollbackState r, RunStatus status, string reason, string finding, CancellationToken ct)
    {
        s.Log.Warn(finding);
        s.Log.Warn(NothingChanged);
        var leftovers = await LeftoversAsync(r, ct).ConfigureAwait(false);
        s.Log.Block(LeftoversTitle, leftovers);
        status.AppOffline = false;
        Finish(status, RunStates.Interrupted,
            StepFailure.WithDetail(Codes.RecoverySkipped, finding + "\n\n" + LeftoversTitle + "\n" + leftovers, reason));
    }

    private const string NothingChanged =
        "Die Wiederherstellung ändert deshalb nichts: keine Datenbankdatei wird zurückgesichert, verschoben oder gelöscht, kein App-Container " +
        "gestartet, gestoppt oder neu erstellt, kein Image und kein Tag geändert oder entfernt, keine Sicherung gelöscht. Klarix bleibt so, wie es jetzt läuft.";

    private const string LeftoversTitle = "Reste dieses Laufs (bei Bedarf von Hand entfernen, im Projektordner auf dem Host):";

    // What the run may have left, each with the command that removes it. Only read here (existence checks; the data folder
    // through a read-only "db inspect").
    private async Task<string> LeftoversAsync(RollbackState r, CancellationToken ct)
    {
        var o = s.Options;
        var sb = new StringBuilder();

        IReadOnlyList<string>? inData;
        try { inData = (await s.Data.InspectAsync(r.DataTarget(), ct).ConfigureAwait(false)).Leftovers; }
        catch (DatabaseException) { inData = null; }
        var archive = Rollback.ArchiveName(r);
        var prune = Rollback.HelperCommand(o, r, ["prune-failed"]);
        if (inData is null)
            sb.Append("- Im Datenordner von Klarix möglicherweise ").Append(archive).Append(" (mit -wal, -shm; nicht prüfbar, falls vorhanden): ")
              .Append("Stand der neuen Version aus einer Rücksicherung. Das nächste erfolgreiche Update löscht ihn. Entfernen (bei angehaltener App): ")
              .Append(prune).Append('\n');
        else if (inData.Count > 0)
            sb.Append("- Im Datenordner von Klarix: ").Append(string.Join(", ", inData))
              .Append(". Stände fehlgeschlagener Versionen aus Rücksicherungen; das nächste erfolgreiche Update löscht sie, ")
              .Append("vorher prüfen, ob darin noch etwas gebraucht wird. Entfernen: ").Append(prune).Append('\n');

        var rollbackImage = r.ImageRepository + ":" + ComposeResolver.RollbackTag;
        bool? tagged;
        try { tagged = await s.Docker.InspectImageAsync(rollbackImage, ct).ConfigureAwait(false) is not null; }
        catch (DockerException) { tagged = null; }
        if (tagged is not false)
            sb.Append("- Image-Tag ").Append(rollbackImage).Append(tagged is null ? " (nicht prüfbar, falls vorhanden)" : "")
              .Append(" (altes Image ").Append(r.OldImageId).Append("). Entfernen: docker image rm ").Append(rollbackImage).Append('\n');

        if (r.BackupFile is { } backup) AppendBackupFiles(sb, backup);
        return sb.Length == 0 ? "Keine gefunden.\n" : sb.ToString();
    }

    private void AppendBackupFiles(StringBuilder sb, string backup)
    {
        var final = Path.Combine(s.Options.BackupDir, backup);
        bool Exists(string path)
        {
            try { return s.Fs.FileExists(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
        if (Exists(final))
            sb.Append("- Sicherung backups/").Append(backup).Append(Exists(final + ".sha256") ? " (mit .sha256)" : " (ohne Prüfsumme)")
              .Append(": Stand vor dem Update. Das nächste erfolgreiche Update löscht sie; wer sie behalten will, kopiert sie vorher woanders hin. ")
              .Append("Entfernen: rm backups/").Append(backup).Append(" backups/").Append(backup).Append(".sha256\n");
        if (Exists(final + ".tmp"))
            sb.Append("- Unvollständige Sicherung backups/").Append(backup).Append(".tmp. Entfernen: rm backups/").Append(backup).Append(".tmp\n");
        if (Exists(final + BackupRepair.UnverifiedSuffix))
            sb.Append("- Ungeprüfte Sicherung backups/").Append(backup).Append(BackupRepair.UnverifiedSuffix)
              .Append(". Entfernen: rm backups/").Append(backup).Append(BackupRepair.UnverifiedSuffix).Append('\n');
    }

    // A run of an updater of protocol 1 (PostgreSQL) that stopped in the middle and was then replaced by this updater (by
    // hand; the self-update only follows a finished run). This updater has no PostgreSQL tools and the app it would bring
    // back is a PostgreSQL version, so it touches nothing: the run is handed to the operator like a changed installation,
    // with what the old run may have left. Nothing here is checked (no database connection); each item says so.
    private void LegacyHandOff(string runId, RunStatus? status)
    {
        var legacy = RollbackStore.ReadLegacy(s.Fs, s.Options, runId);
        status ??= new RunStatus(runId, legacy?.FromVersion ?? "v0.0.0", legacy?.TargetVersion ?? "v0.0.0", legacy?.StartedAt ?? s.Clock.UtcNow);
        var finding = "Dieser Lauf wurde von einem Updater der PostgreSQL-Zeit (Protokoll 1) begonnen und unterbrochen" +
                      (legacy?.Phase is { } phase ? $" (Phase {phase})" : "") +
                      ". Dieser Updater arbeitet nur mit der SQLite-Datei von Klarix und kann diesen Lauf nicht zu Ende führen.";
        s.Log.Warn(finding);
        s.Log.Warn(NothingChanged);

        var sb = new StringBuilder();
        var db = legacy?.Database ?? "<Datenbank>";
        var stamp = legacy?.StartedAt is { } started ? started.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) : "<Zeitstempel>";
        sb.Append("- Ist die App angehalten, starte sie wieder: docker compose up -d ").Append(s.Options.AppService).Append('\n');
        sb.Append("- Möglicherweise in PostgreSQL (nicht prüfbar, falls vorhanden): die Datenbanken ").Append(db).Append("_rollback und ")
          .Append(db).Append("_failed_").Append(stamp).Append(". Entfernen: docker compose exec postgres psql -U <Datenbankbenutzer> -d postgres -c 'DROP DATABASE \"<Name>\"'\n");
        if (legacy?.ImageRepository is { } repository)
            sb.Append("- Möglicherweise der Image-Tag ").Append(repository).Append(':').Append(ComposeResolver.RollbackTag)
              .Append(legacy.OldImageId is { } old ? " (altes Image " + old + ")" : "")
              .Append(". Entfernen: docker image rm ").Append(repository).Append(':').Append(ComposeResolver.RollbackTag).Append('\n');
        if (legacy?.BackupFile is { } dump)
            sb.Append("- Die Sicherung backups/").Append(dump).Append(" (PostgreSQL-Dump) mit .sha256 und gegebenenfalls .tmp. ")
              .Append("Das nächste erfolgreiche Update löscht sie; wer sie behalten will, kopiert sie vorher woanders hin.\n");
        var leftovers = sb.ToString();
        s.Log.Block(LeftoversTitle, leftovers);
        status.AppOffline = false;
        Finish(status, RunStates.Interrupted,
            StepFailure.WithDetail(Codes.RecoverySkipped, finding + "\n\n" + LeftoversTitle + "\n" + leftovers, InstallationChanged));
    }

    private RunStatus? LoadStatus(string runId)
    {
        if (s.Status.ReadRunStatus(runId) is { RunId: not null, FromVersion: not null, TargetVersion: not null } file)
            return RunStatus.From(file);

        // No status yet: the request copy names the versions.
        var path = Path.Combine(s.Options.RunsDir, runId, RequestFileName);
        try
        {
            if (!s.Fs.FileExists(path)) return null;
            var parsed = ParseRequest(s.Fs.ReadAllBytes(path, MaxRequestBytes));
            return parsed.IsValid ? new RunStatus(runId, parsed.Value!.FromVersion, parsed.Value.TargetVersion, s.Clock.UtcNow) : null;
        }
        catch (IOException) { return null; }
    }

    private void Finish(RunStatus? status, string state, StepFailure? failure)
    {
        if (status is null)
        {
            s.Log.Warn("Für diesen Lauf ist kein Status bekannt; die Statusdatei bleibt unverändert.");
            return;
        }
        status.Finish(state, failure?.ToRunError(RunLog.PublicLogName(status.RunId), s.Log.Scrub), s.Clock.UtcNow);
        s.Status.Write(status);
        s.Log.Info($"Update {status.RunId} beendet: {state}.");
    }
}
