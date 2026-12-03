using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Release;

namespace Klarix.Updater.Run;

// Step 1: everything that can refuse the update while nothing has been changed yet. Each
// check throws a StepFailure with its contract code; the run then ends "refused".
public sealed class Preflight(UpdaterServices s)
{
    public const int RebootPendingExitCode = 10;

    public async Task RunAsync(RunContext ctx, CancellationToken ct = default)
    {
        var o = s.Options;
        var request = ctx.Request;

        // Docker reachable.
        string dockerVersion;
        try { dockerVersion = await s.Docker.ServerVersionAsync(ct).ConfigureAwait(false); }
        catch (DockerException ex) { throw StepFailure.WithDetail(Codes.DockerUnreachable, ex.Detail, ex.Reason); }
        s.Log.Info($"Docker erreichbar (Server {Text.Param(dockerVersion)}).");

        // App container, image with a channel tag, project folder, compose files.
        var compose = await ResolveAsync(ct).ConfigureAwait(false);
        ctx.Compose = compose;
        ctx.OldImageId = compose.App.ImageId;
        if (!RollbackStore.ImageIdPattern().IsMatch(compose.App.ImageId))
            throw StepFailure.WithDetail(Codes.ImageUnverified, "The running container reports no image ID.", "old_image_id");
        s.Log.Info($"App-Container gefunden: Projekt {compose.Project}, Dienst {compose.AppService}, Image {compose.App.ConfigImage} " +
                   $"(Kanal {ReleaseOffers.ChannelNameOf(compose.InstallChannel)}).");

        // The requested channel must be one this installation follows.
        TargetSelection.CheckChannel(ctx.TargetChannel, compose.InstallChannel);

        // The running version: the image label, cross-checked with the app's own answer.
        await ReadRunningVersionAsync(ctx, compose, ct).ConfigureAwait(false);
        if (request.FromVersion != ctx.RunningVersion)
            throw new StepFailure(Codes.FromMismatch, request.FromVersion, ctx.RunningVersion!);

        // Mounts: what Compose would create now must be what the container has (relative bind mounts!).
        ComposeServiceConfig planned;
        try { planned = await s.Docker.ComposeConfigAsync(compose.Target, compose.AppService, ct).ConfigureAwait(false); }
        catch (DockerException ex) { throw StepFailure.WithDetail(Codes.ProjectMismatch, ex.Detail, ex.Reason); }
        if (MountComparer.FirstDifference(planned, compose.App.Mounts) is { } differing)
            throw StepFailure.WithDetail(Codes.MountsDiffer,
                $"The mount at {differing} would be created differently by the compose file as the updater resolves it.", differing);
        s.Log.Info("Einhängepunkte der App stimmen mit der Compose-Datei überein.");

        await CheckDataAsync(ctx, compose, ct).ConfigureAwait(false);
        await CheckRebootAsync(compose, ct).ConfigureAwait(false);
    }

    private async Task<ComposeContext> ResolveAsync(CancellationToken ct)
    {
        try { return await ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, s.Hostname, ct).ConfigureAwait(false); }
        catch (DockerException ex) { throw StepFailure.WithDetail(Codes.DockerUnreachable, ex.Detail, ex.Reason); }
    }

    private async Task ReadRunningVersionAsync(RunContext ctx, ComposeContext compose, CancellationToken ct)
    {
        ImageInfo? image;
        try { image = await s.Docker.InspectImageAsync(compose.App.ImageId, ct).ConfigureAwait(false); }
        catch (DockerException ex) { throw StepFailure.WithDetail(Codes.DockerUnreachable, ex.Detail, ex.Reason); }
        var label = image?.Labels.GetValueOrDefault("org.opencontainers.image.version");
        var running = label is null ? null : "v" + label;
        if (!ReleaseOffers.IsVersionString(running))
            throw StepFailure.WithDetail(Codes.FromMismatch, "The running image has no valid org.opencontainers.image.version label.",
                ctx.Request.FromVersion, "unknown");
        ctx.RunningVersion = running;

        // The channel of a five-segment version is not in the version itself: the app tells it. A release
        // version (three segments) is always the release channel.
        var answer = await s.Probe.ProbeAsync(ct).ConfigureAwait(false);
        if (answer.Version is { } v)
        {
            if (v.EntryVersion != running)
                throw StepFailure.WithDetail(Codes.FromMismatch,
                    $"Image label {running}, /api/version {v.EntryVersion}.", ctx.Request.FromVersion, v.EntryVersion);
            ctx.RunningChannel = ReleaseOffers.TryParseChannelName(v.Channel, out var ch) ? ch : null;
        }
        if (ctx.RunningChannel is null)
        {
            // Without an answer the stricter assumption: beta ranks above nightly, so fewer targets count as newer.
            ctx.RunningChannel = running!.Count(c => c == '.') == 2 ? BuildChannel.Release : BuildChannel.Beta;
            s.Log.Warn($"Die App beantwortet /api/version nicht; als Kanal der laufenden Version wird {ReleaseOffers.ChannelNameOf(ctx.RunningChannel.Value)} angenommen.");
        }
        s.Log.Info($"Laufende Version {running} (Kanal {ReleaseOffers.ChannelNameOf(ctx.RunningChannel.Value)}).");
    }

    // The app's SQLite file through a helper container (SqliteFileStore): it must exist, and both places the update writes
    // to must have room before anything is changed:
    //   /backups   twice klarix.db plus its -wal: the copy itself and room for the next update's copy next to the kept ones;
    //   /data      klarix.db plus its -wal plus 10 MB: a rollback first copies the backup into the data folder
    //              (klarix.db.rollback.tmp) and only then moves the current state aside, so for a moment both are there.
    // Free space that cannot be measured is not "enough": refused with its own code, the cause in the detail.
    private async Task CheckDataAsync(RunContext ctx, ComposeContext compose, CancellationToken ct)
    {
        DataStoreTarget target;
        try { target = DataMounts.Resolve(compose, s.Options); }
        catch (DatabaseException ex) { throw StepFailure.WithDetail(Codes.DbUnreachable, ex.Detail, ex.Reason); }
        ctx.Data = target;

        DataFileInfo info;
        try { info = await s.Data.InspectAsync(target, ct).ConfigureAwait(false); }
        catch (DatabaseException ex) { throw StepFailure.WithDetail(Codes.DbUnreachable, ex.Detail, ex.Reason); }
        if (!info.DatabaseExists)
            throw StepFailure.WithDetail(Codes.DbUnreachable,
                $"There is no {SqliteFiles.DatabaseName} in the app's data folder ({target.DataMount}).", "data_file_missing");
        var size = info.DatabaseBytes + info.WalBytes;
        ctx.DatabaseSize = size;
        s.Log.Info($"Datenbankdatei {SqliteFiles.DatabaseName} gefunden ({Text.Mb(info.DatabaseBytes)} MB, WAL {Text.Mb(info.WalBytes)} MB).");
        if (info.Leftovers.Count > 0)
            s.Log.Info($"Im Datenordner liegen Reste früherer Rücksicherungen ({string.Join(", ", info.Leftovers)}); das nächste erfolgreiche Update löscht sie.");

        var neededBackups = size * 2;
        if (info.BackupsFreeBytes is not { } backupsFree)
            throw StepFailure.WithDetail(Codes.DiskUnmeasurable,
                $"Free space of the backup directory ({s.Options.BackupDir}) could not be measured: {info.BackupsFreeError}", UpdateProtocol.DiskLocations.Backups);
        if (backupsFree < neededBackups)
            throw new StepFailure(Codes.DiskSpace, Text.Mb(neededBackups), Text.Mb(backupsFree), UpdateProtocol.DiskLocations.Backups);
        s.Log.Info($"Platz für die Sicherung: {Text.Mb(backupsFree)} MB frei, {Text.Mb(neededBackups)} MB nötig.");

        // The app's own verified copy before pending migrations is written into its backup root; by default that is
        // <data>/backups, the same volume. It is there when a rollback starts, so the rollback copy needs a second database size.
        var neededData = size + DataReserveBytes + (AppBackupsShareDataVolume(compose) ? size : 0);
        if (info.DataFreeBytes is not { } dataFree)
            throw StepFailure.WithDetail(Codes.DiskUnmeasurable,
                $"Free space of the app's data folder could not be measured: {info.DataFreeError}", UpdateProtocol.DiskLocations.DataVolume);
        if (dataFree < neededData)
            throw StepFailure.WithDetail(Codes.DiskSpace,
                "Location: the app's data folder; a rollback places a copy of the database there before it replaces klarix.db.",
                Text.Mb(neededData), Text.Mb(dataFree), UpdateProtocol.DiskLocations.DataVolume);
        s.Log.Info($"Platz im Datenordner für eine Rücksicherung: {Text.Mb(dataFree)} MB frei, {Text.Mb(neededData)} MB nötig.");
    }

    public const long DataReserveBytes = 10L * 1024 * 1024;

    // True when the app's backup root (BACKUP_PATH, default <data>/backups) lies on the volume of its data folder: unset, or the
    // mount that holds the path is the data mount. A path on another mount, or in the container's own layer, is not that volume.
    internal static bool AppBackupsShareDataVolume(ComposeContext compose)
    {
        var appData = (compose.App.Environment.GetValueOrDefault("DATA_PATH") is { Length: > 0 } d ? d.Trim() : DataMounts.DefaultAppDataDir).TrimEnd('/');
        if (compose.App.Environment.GetValueOrDefault("BACKUP_PATH") is not { } raw || string.IsNullOrWhiteSpace(raw)) return true;
        var backup = raw.Trim().TrimEnd('/');
        var holder = compose.App.Mounts
            .Where(m => m.Type is "volume" or "bind")
            .Select(m => m.Destination.TrimEnd('/'))
            .Where(dest => backup == dest || backup.StartsWith(dest + "/", StringComparison.Ordinal))
            .OrderByDescending(dest => dest.Length)
            .FirstOrDefault();
        return holder is not null && holder == appData;
    }

    // Debian/Ubuntu hosts flag a pending reboot with /var/run/reboot-required. A throwaway container of the
    // updater's own image looks at the host's /run read-only (no network, no capabilities, user nobody).
    // A host without that convention, or a probe that cannot run, counts as "no reboot pending".
    private async Task CheckRebootAsync(ComposeContext compose, CancellationToken ct)
    {
        var probe = RebootProbe(compose.Self.ImageId, s.Options);
        int exit;
        try { exit = await s.Docker.RunAsync(probe, ct).ConfigureAwait(false); }
        catch (DockerException ex)
        {
            s.Log.Warn($"Prüfung auf ausstehenden Neustart nicht möglich ({ex.Reason}); sie gilt als bestanden.");
            return;
        }
        if (exit == RebootPendingExitCode) throw new StepFailure(Codes.RebootPending);
        if (exit != 0) s.Log.Warn($"Prüfung auf ausstehenden Neustart lieferte Code {exit}; sie gilt als bestanden.");
        else s.Log.Info("Kein Neustart des Servers ausstehend.");
    }

    public static HelperContainer RebootProbe(string ownImageId, UpdaterOptions o) => new(
        Image: ownImageId,
        Name: null,
        Detach: false,
        User: "65534:65534",
        GroupAdd: [],
        Mounts: ["type=bind,src=/run,dst=" + o.HostRunMount + ",readonly"],
        Environment: new Dictionary<string, string>(),
        Labels: new Dictionary<string, string>(),
        Entrypoint: o.ProgramPath,
        Command: ["probe-reboot"],
        Tmpfs: false);
}
