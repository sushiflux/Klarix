using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using Klarix.Updater.Release;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Run;

// One update run. The forward steps in order (weights in RunStatus):
//   preflight -> fetch_list -> pull -> stop_app -> backup -> backup_verify -> start_app -> health -> cleanup
// and where a failure leaves the system:
//   preflight, fetch_list           nothing changed                         -> refused
//   pull                            only an image was downloaded            -> failed
//   stop_app, backup, backup_verify app stopped, database untouched         -> old container started again -> failed
//   start_app, health               new container started (data may change) -> Rollback: image AND database back -> rolled_back
//   any failure of the way back                                             -> rollback_failed (manual steps in log and detail)
//   a stop of the updater at any point (also during the way back)           -> left exactly as a kill leaves it (lock,
//                                                                              rollback record, "running"); Recovery
//                                                                              finishes the run at the next start
public sealed class UpdateRun(UpdaterServices s)
{
    private UpdaterOptions O => s.Options;

    public async Task<RunStatus> ExecuteAsync(UpdateRequest request, CancellationToken ct = default)
    {
        var status = new RunStatus(request.Id, request.FromVersion, request.TargetVersion, s.Clock.UtcNow);
        var ctx = new RunContext(request, status);
        var runDir = Path.Combine(O.RunsDir, request.Id);
        s.Fs.CreateDirectory(runDir);
        s.Fs.WriteAtomic(Path.Combine(runDir, RequestFileName), Serialize(request));
        s.Log.BeginRun(request.Id);
        s.Log.Info($"Update-Anfrage {request.Id} übernommen: {request.FromVersion} -> {request.TargetVersion} (Kanal {request.TargetChannel}), " +
                   $"angefordert von {request.RequestedBy.UserName} (Id {request.RequestedBy.UserId}).");

        if (!s.Fs.TryCreateNew(O.LockPath, Encoding.UTF8.GetBytes(request.Id + "\n" + FormatTimestamp(s.Clock.UtcNow) + "\n")))
        {
            s.Log.Error("Ein anderes Update hält die Sperre; diese Anfrage wird abgelehnt.");
            Finish(ctx, RunStates.Refused, new StepFailure(Codes.Busy));
            s.Log.EndRun();
            return status;
        }

        var stopped = false;
        try
        {
            s.Status.Write(status);
            await RunForwardAsync(ctx, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // A stop (SIGTERM) must leave exactly what a kill at this point leaves: the lock, the rollback record
            // and the status of a running run. Only then does the Recovery at the next start find the run and
            // finish it (old version back, or the healthy new version completed). Releasing the lock here left a
            // run that nobody ever finished: "running" for ever, the app stopped or the rollback leftovers kept.
            stopped = true;
            s.Log.Warn($"Der Updater wurde während des Updates {request.Id} gestoppt (Schritt {StepLabel(status.CurrentStep ?? "?")}). " +
                       "Sperre und Rücksicherungsdaten bleiben; beim nächsten Start schließt die Wiederherstellung den Lauf ab.");
            throw;
        }
        finally
        {
            if (!stopped)
            {
                s.Fs.DeleteFile(O.LockPath);
                try { new Retention(s).PruneRuns(request.Id); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { s.Log.Warn("Aufräumen alter Läufe fehlgeschlagen: " + ex.Message); }
                s.Log.Info($"Update {request.Id} beendet: {status.State}.");
            }
            s.Log.EndRun();
        }

        if (status.State == RunStates.Succeeded && ctx.Compose is { } compose)
            await new SelfUpdate(s).TryStartAsync(compose, request.TargetVersion, ctx.TargetChannel, request.Id, ct).ConfigureAwait(false);
        return status;
    }

    private async Task RunForwardAsync(RunContext ctx, CancellationToken ct)
    {
        try
        {
            await Step(ctx, StepIds.Preflight, () => new Preflight(s).RunAsync(ctx, ct), ct).ConfigureAwait(false);
            await Step(ctx, StepIds.FetchList, () => FetchListAsync(ctx, ct), ct).ConfigureAwait(false);
            await Step(ctx, StepIds.Pull, () => PullAsync(ctx, ct), ct).ConfigureAwait(false);
            await Step(ctx, StepIds.StopApp, () => StopAppAsync(ctx, ct), ct).ConfigureAwait(false);
            await Step(ctx, StepIds.Backup, () => BackupAsync(ctx, ct), ct).ConfigureAwait(false);
            await Step(ctx, StepIds.BackupVerify, () => VerifyAsync(ctx, ct), ct).ConfigureAwait(false);
            await Step(ctx, StepIds.StartApp, () => StartAppAsync(ctx, ct), ct).ConfigureAwait(false);
            await Step(ctx, StepIds.Health, () => HealthAsync(ctx, ct), ct).ConfigureAwait(false);
        }
        catch (StepFailure failure)
        {
            await HandleFailureAsync(ctx, failure, ct).ConfigureAwait(false);
            return;
        }

        // From here the update has succeeded; cleanup never turns it into a failure.
        ctx.Status.Begin(StepIds.Cleanup, s.Clock.UtcNow);
        s.Status.Write(ctx.Status);
        await new Cleanup(s).RunAsync(ctx.Rollback!, ct).ConfigureAwait(false);
        ctx.Status.Done(StepIds.Cleanup, s.Clock.UtcNow);
        Finish(ctx, RunStates.Succeeded, null);
        s.Log.Info($"Update erfolgreich: {ctx.Request.TargetVersion} läuft (Image {ctx.NewImageId}).");
    }

    // Runs one step: status "running" before, "done" after; any exception becomes a StepFailure with the
    // step's own code, so nothing unexpected escapes the state machine. The one exception is the updater's own
    // stop: it passes through untouched (the step stays "running", as after a kill). A cancellation that is not
    // the stop (a timeout inside some component) is an ordinary failure of the step.
    private async Task Step(RunContext ctx, string stepId, Func<Task> body, CancellationToken ct)
    {
        ctx.Status.Begin(stepId, s.Clock.UtcNow);
        s.Status.Write(ctx.Status);
        s.Log.Info("Schritt " + StepLabel(stepId) + " ...");
        try
        {
            await body().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not StepFailure && !(ex is OperationCanceledException && ct.IsCancellationRequested))
        {
            ctx.Status.Fail(stepId, s.Clock.UtcNow);
            ctx.FailedStep = stepId;
            throw MapUnexpected(stepId, ex, ctx);
        }
        catch (StepFailure)
        {
            ctx.Status.Fail(stepId, s.Clock.UtcNow);
            ctx.FailedStep = stepId;
            throw;
        }
        ctx.Status.Done(stepId, s.Clock.UtcNow);
        s.Status.Write(ctx.Status);
    }

    internal static StepFailure MapUnexpected(string stepId, Exception ex, RunContext ctx)
    {
        var (reason, detail) = ex switch
        {
            DockerException d => (d.Reason, d.Detail ?? d.Message),
            DatabaseException d => (d.Reason, d.Detail ?? d.Message),
            _ => ("internal", ex.GetType().Name + ": " + ex.Message),
        };
        return stepId switch
        {
            StepIds.Preflight => StepFailure.WithDetail(Codes.DockerUnreachable, detail, reason),
            StepIds.FetchList => StepFailure.WithDetail(Codes.SourceFailed, detail, reason),
            StepIds.Pull => StepFailure.WithDetail(Codes.PullFailed, detail, ctx.NewImageReference ?? "-", reason),
            // There is no own code for a failed stop; the run ends like a failed backup (old version back, data unchanged).
            StepIds.StopApp => StepFailure.WithDetail(Codes.BackupFailed, detail, "stop_failed:" + reason),
            StepIds.Backup => StepFailure.WithDetail(Codes.BackupFailed, detail, reason),
            StepIds.BackupVerify => StepFailure.WithDetail(Codes.BackupVerifyFailed, detail, reason),
            _ => StepFailure.WithDetail(Codes.StartFailed, detail, reason),
        };
    }

    private async Task HandleFailureAsync(RunContext ctx, StepFailure failure, CancellationToken ct)
    {
        // A failure that surfaces while the updater is being stopped starts no way back with a token that is
        // already cancelled (it would break off after its first call and end in a misleading rollback_failed).
        // The run is left as a kill at this point leaves it; the Recovery at the next start takes over.
        ct.ThrowIfCancellationRequested();
        s.Log.Error($"Schritt {StepLabel(ctx.FailedStep ?? "?")} fehlgeschlagen: {failure.Code} [{string.Join(", ", failure.Params)}]");
        if (failure.Detail is { Length: > 0 } detail) s.Log.Block("Technische Einzelheiten:", detail);
        ctx.Status.SkipPendingForward();

        switch (ctx.FailedStep)
        {
            case StepIds.Preflight or StepIds.FetchList:
                Finish(ctx, RunStates.Refused, failure);
                s.Log.Info("Es wurde nichts verändert.");
                return;
            case StepIds.Pull:
                Finish(ctx, RunStates.Failed, failure);
                s.Log.Info("Es wurde nichts verändert (die App lief die ganze Zeit).");
                return;
            case StepIds.StopApp or StepIds.Backup or StepIds.BackupVerify when ctx.Rollback is null:
                // The rollback record could not even be written: the app was never stopped.
                Finish(ctx, RunStates.Failed, failure);
                return;
            case StepIds.StopApp or StepIds.Backup or StepIds.BackupVerify:
            {
                var ok = await new Rollback(s).RestartOldAsync(ctx.Rollback!, ctx.Status, ct).ConfigureAwait(false);
                if (ok)
                {
                    Finish(ctx, RunStates.Failed, failure);
                    s.Log.Info("Die alte Version läuft wieder, die Datenbank wurde nicht verändert.");
                }
                else
                {
                    Finish(ctx, RunStates.RollbackFailed, Rollback.FailureFor(s, ctx.Rollback!, failure, databaseRestored: false));
                }
                return;
            }
            default:
            {
                var result = await new Rollback(s).RunAsync(ctx.Rollback!, ctx.Status, failure, ct).ConfigureAwait(false);
                Finish(ctx, result.Ok ? RunStates.RolledBack : RunStates.RollbackFailed, result.Ok ? failure : result.Failure!);
                return;
            }
        }
    }

    private void Finish(RunContext ctx, string state, StepFailure? failure)
    {
        var error = failure?.ToRunError(RunLog.PublicLogName(ctx.Request.Id), s.Log.Scrub);
        ctx.Status.Finish(state, error, s.Clock.UtcNow);
        s.Status.Write(ctx.Status);
    }

    // ── Steps ─────────────────────────────────────────────────

    private async Task FetchListAsync(RunContext ctx, CancellationToken ct)
    {
        var offers = await s.Source.FetchAsync(ct).ConfigureAwait(false);
        s.Log.Info($"Release-Liste geladen: {offers.Count} Versionen.");
        ReleaseOffers.TryParseVersion(ctx.RunningVersion, out var running);
        var target = TargetSelection.Select(offers, ctx.Request.TargetVersion, ctx.TargetChannel, ctx.Compose!.InstallChannel,
            running, ctx.RunningChannel!.Value, ctx.RunningVersion!);
        s.Log.Info($"Ziel bestätigt: {target.Tag} ist die neueste Version des Kanals und neuer als {ctx.RunningVersion}.");
    }

    private async Task PullAsync(RunContext ctx, CancellationToken ct)
    {
        var compose = ctx.Compose!;
        var reference = compose.ImageRepository + ":" + ReleaseOffers.VersionImageTagOf(ctx.Request.TargetVersion);
        ctx.NewImageReference = reference;
        s.Log.Info($"Lade {reference} ...");
        try { await s.Docker.PullAsync(reference, ct).ConfigureAwait(false); }
        catch (DockerException ex) { throw StepFailure.WithDetail(Codes.PullFailed, ex.Detail, reference, ex.Reason); }

        var image = await s.Docker.InspectImageAsync(reference, ct).ConfigureAwait(false)
                    ?? throw new StepFailure(Codes.PullFailed, reference, "not_found");
        var digest = ImageChecks.Verify(image, compose.ImageRepository, ctx.Request.TargetVersion, O.ExpectedImageSource, ctx.OldImageId!);
        ctx.NewImageId = image.Id;
        ctx.Status.TargetDigest = digest;
        ctx.Status.ImageId = image.Id;
        s.Log.Info($"Image geprüft: Version {Text.Bare(ctx.Request.TargetVersion)}, Quelle {O.ExpectedImageSource}, Digest {digest}, Image-ID {image.Id}.");
    }

    private async Task StopAppAsync(RunContext ctx, CancellationToken ct)
    {
        var compose = ctx.Compose!;
        ctx.Rollback = new RollbackState(
            Schema: 1, RunId: ctx.RunId, Phase: RollbackPhases.Stopping,
            Project: compose.Project, AppService: compose.AppService, ProjectDirectory: compose.Target.ProjectDirectory,
            ComposeFiles: compose.Target.Files, ImageRepository: compose.ImageRepository, ChannelTag: compose.ChannelTag,
            OldImageId: ctx.OldImageId!, NewImageId: ctx.NewImageId, OldContainerId: compose.AppContainerId,
            Database: O.Database, RollbackDatabase: O.RollbackDatabase, BackupFile: null,
            FromVersion: ctx.Request.FromVersion, TargetVersion: ctx.Request.TargetVersion, TargetChannel: ctx.Request.TargetChannel,
            RunningChannel: ctx.RunningChannel is { } rc ? ReleaseOffers.ChannelNameOf(rc) : null,
            MigrationsBefore: null, SchemaHashBefore: null, StartedAt: ctx.Status.StartedAt);
        RollbackStore.Write(s.Fs, O, ctx.Rollback);

        // The browsers switch to "restarting" before the app goes away.
        ctx.Status.AppOffline = true;
        s.Status.Write(ctx.Status);
        await s.Docker.StopAsync(compose.AppContainerId, ct).ConfigureAwait(false);
        SetPhase(ctx, RollbackPhases.Stopped);
        s.Log.Info("App angehalten.");
    }

    private async Task BackupAsync(RunContext ctx, CancellationToken ct)
    {
        try
        {
            ctx.Before = await s.Database.FingerprintAsync(O.Database, ct).ConfigureAwait(false);
        }
        catch (DatabaseException ex) { throw StepFailure.WithDetail(Codes.BackupFailed, ex.Detail, ex.Reason); }
        ctx.Rollback = ctx.Rollback! with { MigrationsBefore = ctx.Before.Migrations, SchemaHashBefore = ctx.Before.SchemaHash };
        RollbackStore.Write(s.Fs, O, ctx.Rollback);
        s.Log.Info($"Stand vor dem Update: {ctx.Before.Migrations.Count} Migrationen, Schema-Prüfsumme {ctx.Before.SchemaHash[..16]}.");

        var name = string.Create(CultureInfo.InvariantCulture,
            $"klarix-{Text.Bare(ctx.Request.FromVersion)}-to-{Text.Bare(ctx.Request.TargetVersion)}-{s.Clock.UtcNow:yyyyMMdd-HHmmss}.dump");
        ctx.DumpTemp = Path.Combine(O.BackupDir, name + ".tmp");
        // The record names the file BEFORE it is written: an updater killed during the dump leaves the half-written
        // ".tmp" file, and the recovery (BackupRepair) finds it by this name.
        var withoutBackup = ctx.Rollback;
        ctx.Rollback = ctx.Rollback with { BackupFile = name };
        RollbackStore.Write(s.Fs, O, ctx.Rollback);
        try { await s.Database.DumpAsync(O.Database, ctx.DumpTemp, ct).ConfigureAwait(false); }
        catch (DatabaseException ex)
        {
            // A failed dump is not a backup: the record says so again, as it did before the name was written early.
            ctx.Rollback = withoutBackup;
            RollbackStore.Write(s.Fs, O, ctx.Rollback);
            throw StepFailure.WithDetail(Codes.BackupFailed, ex.Detail, ex.Reason);
        }
        s.Log.Info($"Sicherung geschrieben: {name}.tmp");
    }

    private async Task VerifyAsync(RunContext ctx, CancellationToken ct)
    {
        var db = s.Database;
        var name = ctx.Rollback!.BackupFile!;
        try
        {
            var entries = await db.ListDumpAsync(ctx.DumpTemp!, ct).ConfigureAwait(false);
            if (entries <= 0) throw new StepFailure(Codes.BackupVerifyFailed, "empty_dump");
            s.Log.Info($"Inhaltsverzeichnis der Sicherung lesbar ({entries} Einträge).");

            if (await db.ExistsAsync(O.RollbackDatabase, ct).ConfigureAwait(false))
            {
                s.Log.Warn($"Eine alte Datenbank {O.RollbackDatabase} lag noch vor und wird ersetzt.");
                await db.DropAsync(O.RollbackDatabase, ct).ConfigureAwait(false);
            }
            await db.CreateLikeAsync(O.RollbackDatabase, O.Database, ct).ConfigureAwait(false);
            await db.RestoreAsync(ctx.DumpTemp!, O.RollbackDatabase, ct).ConfigureAwait(false);
            s.Log.Info($"Sicherung vollständig in {O.RollbackDatabase} zurückgespielt.");

            var original = await db.RowCountsAsync(O.Database, ct).ConfigureAwait(false);
            var copy = await db.RowCountsAsync(O.RollbackDatabase, ct).ConfigureAwait(false);
            if (FirstCountDifference(original, copy) is { } diff)
                throw StepFailure.WithDetail(Codes.BackupVerifyFailed, diff, "row_counts");
            var copyFingerprint = await db.FingerprintAsync(O.RollbackDatabase, ct).ConfigureAwait(false);
            if (!copyFingerprint.Migrations.SequenceEqual(ctx.Before!.Migrations, StringComparer.Ordinal))
                throw StepFailure.WithDetail(Codes.BackupVerifyFailed,
                    $"Migrations: original {ctx.Before.Migrations.Count}, copy {copyFingerprint.Migrations.Count}.", "migrations");
            s.Log.Info($"Kopie geprüft: {original.Count} Tabellen mit {original.Values.Sum()} Zeilen, Migrationen gleich.");
        }
        catch (DatabaseException ex) { throw StepFailure.WithDetail(Codes.BackupVerifyFailed, ex.Detail, ex.Reason); }

        var final = Path.Combine(O.BackupDir, name);
        s.Fs.Move(ctx.DumpTemp!, final);
        var sha = s.Fs.Sha256Hex(final);
        s.Fs.WriteAtomic(final + ".sha256", Encoding.UTF8.GetBytes(sha + "  " + name + "\n"));
        ctx.Status.BackupFile = name;
        SetPhase(ctx, RollbackPhases.Verified);
        s.Log.Info($"Sicherung geprüft und abgelegt: {name} (SHA-256 {sha}).");
    }

    internal static string? FirstCountDifference(IReadOnlyDictionary<string, long> a, IReadOnlyDictionary<string, long> b)
    {
        foreach (var table in a.Keys.Union(b.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            var x = a.TryGetValue(table, out var va) ? va : -1;
            var y = b.TryGetValue(table, out var vb) ? vb : -1;
            if (x != y) return $"Table {table}: original {(x < 0 ? "missing" : x)}, copy {(y < 0 ? "missing" : y)}.";
        }
        return null;
    }

    private async Task StartAppAsync(RunContext ctx, CancellationToken ct)
    {
        var compose = ctx.Compose!;
        // From this point on the database is always swapped back on failure.
        SetPhase(ctx, RollbackPhases.Starting);
        await s.Docker.TagAsync(ctx.OldImageId!, compose.RollbackImage, ct).ConfigureAwait(false);
        await s.Docker.TagAsync(ctx.NewImageId!, compose.ChannelImage, ct).ConfigureAwait(false);
        s.Log.Info($"{compose.ChannelImage} zeigt jetzt auf {ctx.NewImageId}; die alte Version bleibt als {compose.RollbackImage}.");
        await s.Docker.ComposeUpAsync(compose.Target, compose.AppService, ct).ConfigureAwait(false);
        SetPhase(ctx, RollbackPhases.Started);
        ctx.Status.AppOffline = false;
        s.Log.Info("Neuer App-Container gestartet.");
    }

    private Task HealthAsync(RunContext ctx, CancellationToken ct) =>
        s.Health.WaitHealthyAsync(ctx.Compose!.Project,
            new HealthWatcher.Expectation(ctx.NewImageId!, ctx.Request.TargetVersion, ctx.Request.TargetChannel),
            O.HealthTimeout, s.Log.Info, ct);

    private void SetPhase(RunContext ctx, string phase)
    {
        ctx.Rollback = ctx.Rollback! with { Phase = phase, NewImageId = ctx.NewImageId ?? ctx.Rollback.NewImageId };
        RollbackStore.Write(s.Fs, O, ctx.Rollback);
    }

    public static string StepLabel(string stepId) => stepId switch
    {
        StepIds.Preflight => "Vorabprüfung",
        StepIds.FetchList => "Release-Liste",
        StepIds.Pull => "Image laden",
        StepIds.StopApp => "App anhalten",
        StepIds.Backup => "Sicherung",
        StepIds.BackupVerify => "Sicherung prüfen",
        StepIds.StartApp => "Neue Version starten",
        StepIds.Health => "Gesundheitsprüfung",
        StepIds.Cleanup => "Aufräumen",
        StepIds.RollbackImage => "Rücksicherung Image",
        StepIds.RollbackDatabase => "Rücksicherung Datenbank",
        StepIds.RollbackHealth => "Rücksicherung Prüfung",
        _ => stepId,
    };
}

// The checks on a pulled image: the labels name the requested version and our repository, a
// registry digest of our repository exists, and it is a different image than the running one.
public static class ImageChecks
{
    public const string VersionLabel = "org.opencontainers.image.version";
    public const string SourceLabel = "org.opencontainers.image.source";

    public static string Verify(ImageInfo image, string repository, string targetVersion, string expectedSource, string oldImageId)
    {
        if (!RollbackStore.ImageIdPattern().IsMatch(image.Id))
            throw StepFailure.WithDetail(Codes.ImageUnverified, "Image ID: " + image.Id, "image_id");
        var version = image.Labels.GetValueOrDefault(VersionLabel);
        if (version != Text.Bare(targetVersion))
            throw StepFailure.WithDetail(Codes.ImageUnverified, $"Label {VersionLabel} = '{version ?? "-"}', expected '{Text.Bare(targetVersion)}'.", "label_version");
        var source = image.Labels.GetValueOrDefault(SourceLabel);
        if (!string.Equals(source?.TrimEnd('/'), expectedSource, StringComparison.OrdinalIgnoreCase))
            throw StepFailure.WithDetail(Codes.ImageUnverified, $"Label {SourceLabel} = '{source ?? "-"}', expected '{expectedSource}'.", "label_source");
        var prefix = repository + "@";
        var digest = image.RepoDigests.Where(d => d.StartsWith(prefix, StringComparison.Ordinal)).Select(d => d[prefix.Length..])
            .FirstOrDefault(d => RollbackStore.ImageIdPattern().IsMatch(d));
        if (digest is null)
            throw StepFailure.WithDetail(Codes.ImageUnverified, "No registry digest of " + repository + ".", "no_digest");
        if (image.Id == oldImageId)
            throw StepFailure.WithDetail(Codes.ImageUnverified, "The pulled image is the running image.", "same_image");
        return digest;
    }
}
