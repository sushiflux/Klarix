using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Run;

// The way back. Everything it needs comes from the rollback record, so the same code serves
// a failing run and the recovery after an updater restart.
//
// Why klarix.db is ALWAYS restored once the new container was started, not only when a migration ran: the app
// also changes data at every start outside migrations (merging duplicate bank connections, normalising user
// names, re-encrypting legacy secrets, seeding lists). The verified backup exists anyway, so the restore costs a
// file copy; what the failing version wrote during its short health window is not lost but kept next to it as
// klarix.db.failed-<stamp> (with -wal and -shm) until the next successful update.
public sealed class Rollback(UpdaterServices s)
{
    public sealed record Result(bool Ok, StepFailure? Failure);

    private UpdaterOptions O => s.Options;

    // The name the failed version's klarix.db is kept under: stable per run (from the run's start time), so a retry
    // or a recovery finds the same name, and the restore knows from it that it already ran (SqliteFiles.Restore).
    public static string ArchiveName(RollbackState r) => SqliteFiles.FailedPrefix + r.FailedStamp();

    private static ComposeTarget TargetOf(RollbackState r) => new(r.Project, r.ProjectDirectory, r.ComposeFiles, []);
    private static string ChannelImage(RollbackState r) => r.ImageRepository + ":" + r.ChannelTag;

    public async Task<Result> RunAsync(RollbackState r, RunStatus status, StepFailure cause, CancellationToken ct = default)
    {
        s.Log.Info($"Rücksicherung startet: {r.FromVersion} und seine Daten werden wiederhergestellt.");
        var databaseRestored = false;
        var step = StepIds.RollbackImage;
        try
        {
            // 1. Image: stop whatever runs now, point the channel tag back at the old image.
            Begin(status, step);
            status.AppOffline = true;
            s.Status.Write(status);
            foreach (var id in await s.Docker.FindContainersAsync(r.Project, r.AppService, ct).ConfigureAwait(false))
                await s.Docker.StopAsync(id, ct).ConfigureAwait(false);
            await s.Docker.TagAsync(r.OldImageId, ChannelImage(r), ct).ConfigureAwait(false);
            s.Log.Info($"{ChannelImage(r)} zeigt wieder auf {r.OldImageId}.");
            Done(status, step);

            // 2. Database: fingerprint of what the failed version left, then the verified backup back as klarix.db. Safe
            //    to repeat: a restore that already ran (also before an earlier stop of the updater) changes nothing.
            step = StepIds.RollbackDatabase;
            Begin(status, step);
            if (r.BackupFile is not { } backup)
                throw new DatabaseException("backup_missing", "The rollback record names no verified backup.");
            await ReportFingerprintAsync(r, status, ct).ConfigureAwait(false);
            var restored = await s.Data.RestoreAsync(r.DataTarget(), backup, r.FailedStamp(), ct).ConfigureAwait(false);
            databaseRestored = true;
            status.DatabaseRestored = true;
            s.Log.Info(restored switch
            {
                { AlreadyDone: true } => $"Die Datenbank war bereits zurückgesichert ({SqliteFiles.DatabaseName} ist der Stand vor dem Update); nichts weiter geändert.",
                { ArchivedAs: { } archived } => $"Datenbank zurückgesichert: {SqliteFiles.DatabaseName} ist wieder der Stand vor dem Update (aus {backup}); " +
                                                 $"der Stand der fehlgeschlagenen Version liegt im Datenordner als {archived}.",
                _ => $"Datenbank zurückgesichert: {SqliteFiles.DatabaseName} ist wieder der Stand vor dem Update (aus {backup}).",
            });
            Done(status, step);

            // 3. The old version again, checked like the new one.
            step = StepIds.RollbackHealth;
            Begin(status, step);
            await s.Docker.ComposeUpAsync(TargetOf(r), r.AppService, ct).ConfigureAwait(false);
            status.AppOffline = false;
            s.Status.Write(status);
            await s.Health.WaitHealthyAsync(r.Project, new HealthWatcher.Expectation(r.OldImageId, r.FromVersion, r.RunningChannel),
                O.HealthTimeout, s.Log.Info, ct).ConfigureAwait(false);
            Done(status, step);
        }
        // The updater's own stop passes through: the record is left as a kill leaves it and the Recovery at the
        // next start runs the way back again. Any other cancellation (a timeout inside a component) is a failure.
        catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
        {
            status.Fail(step, s.Clock.UtcNow);
            var reason = ex switch
            {
                StepFailure f => f.Code + (f.Params.Count > 0 ? ":" + string.Join(",", f.Params) : ""),
                DockerException d => "docker:" + d.Reason,
                DatabaseException d => "database:" + d.Reason,
                _ => "internal",
            };
            var detail = ex switch
            {
                StepFailure f => f.Detail,
                DockerException d => d.Detail,
                DatabaseException d => d.Detail,
                _ => ex.GetType().Name + ": " + ex.Message,
            };
            s.Log.Error($"Rücksicherung fehlgeschlagen im Schritt {UpdateRun.StepLabel(step)}: {reason}");
            if (detail is { Length: > 0 }) s.Log.Block("Technische Einzelheiten:", detail);
            return new Result(false, FailureFor(s, r, cause, databaseRestored, reason));
        }

        // Best effort: the rollback tag is no longer needed (the channel tag holds the old image again).
        try { await s.Docker.RemoveImageAsync(r.ImageRepository + ":" + ComposeResolver.RollbackTag, ct).ConfigureAwait(false); }
        catch (DockerException) { }
        s.Log.Info($"Rücksicherung abgeschlossen: {r.FromVersion} läuft wieder mit dem Datenstand vor dem Update.");
        return new Result(true, null);
    }

    // A failure before the new container started (stop, backup, verification): klarix.db was never
    // touched, so only the old container is started again (the same container, or recreated from the
    // channel tag, which still points at the old image).
    public async Task<bool> RestartOldAsync(RollbackState r, RunStatus status, CancellationToken ct = default)
    {
        s.Log.Info($"Die alte Version {r.FromVersion} wird wieder gestartet.");
        Begin(status, StepIds.RollbackHealth);
        try
        {
            var running = await s.Docker.InspectContainerAsync(r.OldContainerId, ct).ConfigureAwait(false);
            if (running is not null && running.ImageId == r.OldImageId)
            {
                if (!running.Running) await s.Docker.StartAsync(r.OldContainerId, ct).ConfigureAwait(false);
            }
            else
            {
                await s.Docker.TagAsync(r.OldImageId, ChannelImage(r), ct).ConfigureAwait(false);
                await s.Docker.ComposeUpAsync(TargetOf(r), r.AppService, ct).ConfigureAwait(false);
            }
            status.AppOffline = false;
            s.Status.Write(status);
            await s.Health.WaitHealthyAsync(r.Project, new HealthWatcher.Expectation(r.OldImageId, r.FromVersion, r.RunningChannel),
                O.HealthTimeout, s.Log.Info, ct).ConfigureAwait(false);
            Done(status, StepIds.RollbackHealth);
            status.DatabaseRestored = false;
            return true;
        }
        catch (Exception ex) when (ex is StepFailure or DockerException or DatabaseException)
        {
            status.Fail(StepIds.RollbackHealth, s.Clock.UtcNow);
            s.Log.Error("Die alte Version konnte nicht wieder gestartet werden: " + ex.Message);
            return false;
        }
    }

    private async Task ReportFingerprintAsync(RollbackState r, RunStatus status, CancellationToken ct)
    {
        try
        {
            var after = await s.Data.FingerprintAsync(r.DataTarget(), ct).ConfigureAwait(false);
            if (r.MigrationsBefore is { } before)
            {
                var ran = !after.Migrations.SequenceEqual(before, StringComparer.Ordinal);
                status.MigrationsRan = ran;
                var added = after.Migrations.Except(before, StringComparer.Ordinal).ToList();
                s.Log.Info(ran
                    ? $"Die neue Version hat Migrationen ausgeführt: {string.Join(", ", added.Take(10))}{(added.Count > 10 ? " ..." : "")}."
                    : "Die neue Version hat keine Migration ausgeführt.");
            }
            if (r.SchemaHashBefore is { } hash)
                s.Log.Info(after.SchemaHash == hash ? "Das Datenbankschema war unverändert." : "Das Datenbankschema wurde von der neuen Version verändert.");
        }
        catch (DatabaseException ex)
        {
            // Not knowing what the failed version did never stops the way back.
            s.Log.Warn($"Stand nach dem Fehlversuch nicht lesbar ({ex.Reason}); die Datenbank wird trotzdem zurückgesichert.");
        }
    }

    private void Begin(RunStatus status, string step)
    {
        status.Begin(step, s.Clock.UtcNow);
        s.Status.Write(status);
        s.Log.Info("Schritt " + UpdateRun.StepLabel(step) + " ...");
    }

    private void Done(RunStatus status, string step)
    {
        status.Done(step, s.Clock.UtcNow);
        s.Status.Write(status);
    }

    // rollback_failed: the code with the reason, the original cause and the exact manual steps in the detail
    // (and in the log, which is where the app's text sends the operator).
    public static StepFailure FailureFor(UpdaterServices s, RollbackState r, StepFailure cause, bool databaseRestored, string? reason = null)
    {
        var steps = ManualSteps(s.Options, r, databaseRestored);
        s.Log.Block("Manuelle Wiederherstellung nötig. Schritte im Projektordner auf dem Host:", steps);
        var detail = new StringBuilder()
            .Append("Ursprünglicher Fehler: ").Append(cause.Code);
        if (cause.Params.Count > 0) detail.Append(" [").Append(string.Join(", ", cause.Params)).Append(']');
        detail.Append('\n');
        if (cause.Detail is { Length: > 0 }) detail.Append(cause.Detail).Append('\n');
        detail.Append('\n').Append("Manuelle Wiederherstellung (im Projektordner auf dem Host):\n").Append(steps);
        return new StepFailure(Codes.RollbackFailed, [reason ?? cause.Code], detail.ToString());
    }

    // The idempotent restore as one command for the host: the same helper container the updater starts (its own image, the
    // app's user, the two folders), so the operator needs no tool of their own and gets the same checks (checksum, lock).
    public static string RestoreCommand(UpdaterOptions o, RollbackState r) =>
        HelperCommand(o, r, ["restore", r.BackupFile ?? "<Sicherung>", r.FailedStamp()]);

    public static string HelperCommand(UpdaterOptions o, RollbackState r, IReadOnlyList<string> verb) =>
        "docker run --rm --network none --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges:true " +
        "--user " + r.HelperUser + " --mount '" + r.DataMount + "' --mount '" + r.BackupsMount + "' " +
        "--entrypoint " + o.ProgramPath + " " + r.HelperImage + " db " + string.Join(' ', verb);

    public static string ManualSteps(UpdaterOptions o, RollbackState r, bool databaseRestored)
    {
        var archive = ArchiveName(r);
        var sb = new StringBuilder();
        sb.Append("1. App anhalten: docker compose stop ").Append(r.AppService).Append('\n');
        if (databaseRestored)
        {
            sb.Append("2. Datenbank: bereits erledigt (").Append(SqliteFiles.DatabaseName).Append(" ist der Stand vor dem Update; ")
              .Append("der Stand der fehlgeschlagenen Version liegt im Datenordner als ").Append(archive).Append(").\n");
        }
        else if (!RollbackPhases.DatabaseMayHaveChanged(r.Phase) || r.BackupFile is null)
        {
            sb.Append("2. Datenbank: nichts zu tun (die neue Version wurde nicht gestartet, ").Append(SqliteFiles.DatabaseName).Append(" ist unverändert).\n");
        }
        else
        {
            sb.Append("2. Datenbank aus der geprüften Sicherung backups/").Append(r.BackupFile).Append(" zurückholen. Der Befehl prüft die Sicherung ")
              .Append("gegen ihre .sha256, legt den jetzigen Stand als ").Append(archive).Append(" im Datenordner ab und darf wiederholt werden:\n")
              .Append("   ").Append(RestoreCommand(o, r)).Append('\n')
              .Append("   Ohne den Updater-Container: im Datenordner von Klarix ").Append(SqliteFiles.DatabaseName).Append(", ")
              .Append(SqliteFiles.DatabaseName).Append("-wal und ").Append(SqliteFiles.DatabaseName).Append("-shm in ")
              .Append(archive).Append(", ").Append(archive).Append("-wal und ").Append(archive).Append("-shm umbenennen, dann backups/")
              .Append(r.BackupFile).Append(" als ").Append(SqliteFiles.DatabaseName).Append(" hineinkopieren (Eigentümer ").Append(r.HelperUser).Append(").\n");
        }
        sb.Append("3. Altes Image wieder als Kanal-Tag setzen: docker tag ").Append(r.OldImageId).Append(' ').Append(ChannelImage(r)).Append('\n');
        sb.Append("4. App neu erstellen: docker compose up -d --no-deps --force-recreate --pull never ").Append(r.AppService).Append('\n');
        sb.Append("5. Prüfen: docker compose ps ").Append(r.AppService).Append(" und docker compose logs ").Append(r.AppService).Append('\n');
        return sb.ToString();
    }
}
