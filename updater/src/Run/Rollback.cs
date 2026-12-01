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
// Why the database is ALWAYS swapped back once the new container was started, not only when a migration
// ran: the app also changes data at every start outside migrations (backend Program.cs: merging duplicate
// bank connections, normalising user names, re-encrypting legacy secrets, seeding lists). The verified copy
// <db>_rollback exists anyway, so the swap costs seconds; what is lost are the writes of the failing version
// during its short health window. Before the new container started, nothing could write (the app was
// stopped), so the swap is lossless in that case as well.
public sealed class Rollback(UpdaterServices s)
{
    public sealed record Result(bool Ok, StepFailure? Failure);

    private UpdaterOptions O => s.Options;

    // The archive name of the failed version's database: stable per run (from the run's start time), so a
    // retry or a recovery finds the same name.
    public static string ArchiveName(RollbackState r) =>
        r.Database + "_failed_" + r.StartedAt.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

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

            // 2. Database: fingerprint of what the failed version left, then the verified copy back in place.
            step = StepIds.RollbackDatabase;
            Begin(status, step);
            await ReportFingerprintAsync(r, status, ct).ConfigureAwait(false);
            var archive = ArchiveName(r);
            await s.Database.SwapAsync(r.Database, r.RollbackDatabase, archive, ct).ConfigureAwait(false);
            databaseRestored = true;
            status.DatabaseRestored = true;
            s.Log.Info($"Datenbank zurückgetauscht: {r.Database} ist wieder der Stand vor dem Update; der Stand der fehlgeschlagenen Version liegt als {archive} vor.");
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

    // A failure before the new container started (stop, backup, verification): the database was never
    // touched, so only the old container is started again (the same container, or recreated from the
    // channel tag, which still points at the old image).
    public async Task<bool> RestartOldAsync(RollbackState r, RunStatus status, CancellationToken ct = default)
    {
        s.Log.Info($"Die alte Version {r.FromVersion} wird wieder gestartet.");
        Begin(status, StepIds.RollbackHealth);
        try
        {
            try { await s.Database.DropAsync(r.RollbackDatabase, ct).ConfigureAwait(false); }
            catch (DatabaseException ex) { s.Log.Warn($"Die unfertige Kopie {r.RollbackDatabase} konnte nicht gelöscht werden ({ex.Reason})."); }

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
            var after = await s.Database.FingerprintAsync(r.Database, ct).ConfigureAwait(false);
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
            s.Log.Warn($"Stand nach dem Fehlversuch nicht lesbar ({ex.Reason}); die Datenbank wird trotzdem zurückgetauscht.");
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

    // The Compose service of the database and the user to give "docker compose exec <service> psql -U <user>" in manual steps.
    internal static (string Service, string User) PsqlTarget(UpdaterOptions o) =>
        (o.DatabaseEnvironment.GetValueOrDefault("PGHOST") is { } h && UpdaterOptions.ServiceNamePattern().IsMatch(h) ? h : "postgres",
         o.DatabaseEnvironment.GetValueOrDefault("PGUSER") ?? "<Datenbankbenutzer>");

    public static string ManualSteps(UpdaterOptions o, RollbackState r, bool databaseRestored)
    {
        var (pgService, user) = PsqlTarget(o);
        var archive = ArchiveName(r);
        var sb = new StringBuilder();
        sb.Append("1. App anhalten: docker compose stop ").Append(r.AppService).Append('\n');
        if (databaseRestored)
        {
            sb.Append("2. Datenbank: bereits erledigt (").Append(r.Database).Append(" ist der Stand vor dem Update).\n");
        }
        else
        {
            sb.Append("2. Datenbank zurückholen, wenn die geprüfte Kopie ").Append(r.RollbackDatabase).Append(" noch existiert:\n")
              .Append("   docker compose exec ").Append(pgService).Append(" psql -U ").Append(user).Append(" -d ").Append(o.MaintenanceDatabase)
              .Append(" -c 'ALTER DATABASE \"").Append(r.Database).Append("\" RENAME TO \"").Append(archive).Append("\"'")
              .Append(" -c 'ALTER DATABASE \"").Append(r.RollbackDatabase).Append("\" RENAME TO \"").Append(r.Database).Append("\"'\n");
            if (r.BackupFile is { } file)
                sb.Append("   Sonst aus der Sicherung (Ordner KLARIX_BACKUP_DIR, Standard ./backups):\n")
                  .Append("   docker compose exec -T ").Append(pgService).Append(" pg_restore -U ").Append(user)
                  .Append(" --clean --if-exists --single-transaction --no-owner -d ").Append(r.Database).Append(" < backups/").Append(file).Append('\n');
        }
        sb.Append("3. Altes Image wieder als Kanal-Tag setzen: docker tag ").Append(r.OldImageId).Append(' ').Append(ChannelImage(r)).Append('\n');
        sb.Append("4. App neu erstellen: docker compose up -d --no-deps --force-recreate --pull never ").Append(r.AppService).Append('\n');
        sb.Append("5. Prüfen: docker compose ps ").Append(r.AppService).Append(" und docker compose logs ").Append(r.AppService).Append('\n');
        return sb.ToString();
    }
}
