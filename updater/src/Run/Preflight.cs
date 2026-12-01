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

        await CheckDatabaseAsync(ctx, compose, ct).ConfigureAwait(false);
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

    private async Task CheckDatabaseAsync(RunContext ctx, ComposeContext compose, CancellationToken ct)
    {
        var o = s.Options;
        // The updater must back up the database the app really uses. DB_NAME unset means the app's legacy
        // default "fluxo" (PostgresConnection.LegacyDefaultDatabaseName).
        var appDb = compose.App.Environment.GetValueOrDefault("DB_NAME") is { Length: > 0 } n ? n : "fluxo";
        if (appDb != o.Database)
            throw StepFailure.WithDetail(Codes.DbUnreachable, $"The app uses database '{appDb}', the updater is set to PGDATABASE '{o.Database}'.", "db_name_differs");
        if (compose.App.Environment.GetValueOrDefault("DB_HOST") is { Length: > 0 } appHost &&
            o.DatabaseEnvironment.GetValueOrDefault("PGHOST") is { Length: > 0 } pgHost && appHost != pgHost)
            throw StepFailure.WithDetail(Codes.DbUnreachable, $"The app uses database host '{appHost}', the updater PGHOST '{pgHost}'.", "db_host_differs");

        DatabaseInfo info;
        try { info = await s.Database.InspectAsync(o.Database, ct).ConfigureAwait(false); }
        catch (DatabaseException ex) { throw StepFailure.WithDetail(Codes.DbUnreachable, ex.Detail, ex.Reason); }
        if (info.ServerMajor > info.ClientMajor)
            throw new StepFailure(Codes.PgVersion, Text.Num(info.ServerMajor), Text.Num(info.ClientMajor));
        if (!info.CanCreateDatabases)
            throw new StepFailure(Codes.DbPrivileges, info.Role);
        ctx.DatabaseSize = info.SizeBytes;
        s.Log.Info($"Datenbank {o.Database} erreichbar (PostgreSQL {info.ServerMajor}, Werkzeuge {info.ClientMajor}, Größe {Text.Mb(info.SizeBytes)} MB).");

        long free;
        try { free = s.Fs.AvailableBytes(o.BackupDir); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Not measurable is not "enough": refused with its own code, the cause in the detail.
            throw StepFailure.WithDetail(Codes.DiskUnmeasurable,
                $"Free space of the backup directory ({o.BackupDir}) could not be measured: {ex.Message}", UpdateProtocol.DiskLocations.Backups);
        }
        var needed = info.SizeBytes * 3;
        if (free < needed) throw new StepFailure(Codes.DiskSpace, Text.Mb(needed), Text.Mb(free), UpdateProtocol.DiskLocations.Backups);
        s.Log.Info($"Platz für die Sicherung: {Text.Mb(free)} MB frei, {Text.Mb(needed)} MB nötig.");

        await CheckDatabaseVolumeAsync(compose, info.SizeBytes, ct).ConfigureAwait(false);
    }

    // The verification restores the dump into "<db>_rollback" next to the live database, in the data
    // directory of the PostgreSQL container. Twice the current size must be free there (the copy plus room
    // for the live database to keep growing while the update runs); a full data volume would take the live
    // database down with it. Measured inside the database container, found as the Compose service named
    // by PGHOST in the same project. A database outside the project (another host, a managed service)
    // cannot be measured from here: the check is skipped and logged.
    private async Task CheckDatabaseVolumeAsync(ComposeContext compose, long databaseSize, CancellationToken ct)
    {
        var host = s.Options.DatabaseEnvironment.GetValueOrDefault("PGHOST");
        var needed = databaseSize * 2;
        IReadOnlyList<string> ids = [];
        if (host is { Length: > 0 } && UpdaterOptions.ServiceNamePattern().IsMatch(host))
        {
            try { ids = await s.Docker.FindContainersAsync(compose.Project, host, ct).ConfigureAwait(false); }
            catch (DockerException ex) { throw StepFailure.WithDetail(Codes.DockerUnreachable, ex.Detail, ex.Reason); }
        }

        var containers = new List<ContainerInfo>();
        foreach (var id in ids)
        {
            ContainerInfo? c;
            try { c = await s.Docker.InspectContainerAsync(id, ct).ConfigureAwait(false); }
            catch (DockerException ex) { throw StepFailure.WithDetail(Codes.DockerUnreachable, ex.Detail, ex.Reason); }
            if (c is { Running: true }) containers.Add(c);
        }
        if (containers.Count == 0)
        {
            s.Log.Warn($"Die Datenbank ({Text.Param(host ?? "ohne PGHOST")}) läuft nicht als Dienst dieses Compose-Projekts; " +
                       "der freie Platz für die Prüfkopie der Datenbank kann nicht gemessen werden und wird nicht geprüft.");
            return;
        }

        // Normally one container; with several (replicas) the smallest free space counts.
        long? free = null;
        string? path = null;
        foreach (var c in containers)
        {
            var dataDir = DatabaseVolume.DataDirectory(c);
            string output;
            try { output = await s.Docker.ExecAsync(c.Id, DatabaseVolume.DfCommand(dataDir), ct).ConfigureAwait(false); }
            catch (DockerException ex)
            {
                // Not measurable is not "enough": the run is refused before anything changed.
                throw StepFailure.WithDetail(Codes.DiskUnmeasurable,
                    $"Free space of the database volume ({dataDir} in service {host}) could not be measured: df failed ({ex.Reason}). {ex.Detail}",
                    UpdateProtocol.DiskLocations.DatabaseVolume);
            }
            if (DatabaseVolume.ParseAvailableBytes(output) is not { } bytes)
                throw StepFailure.WithDetail(Codes.DiskUnmeasurable,
                    $"Free space of the database volume ({dataDir} in service {host}) could not be measured: unexpected df output:\n{output}",
                    UpdateProtocol.DiskLocations.DatabaseVolume);
            if (free is null || bytes < free) { free = bytes; path = dataDir; }
        }

        if (free < needed)
            throw StepFailure.WithDetail(Codes.DiskSpace,
                $"Location: database volume ({path} in service {host}); the verification restores a copy of the database there.",
                Text.Mb(needed), Text.Mb(free!.Value), UpdateProtocol.DiskLocations.DatabaseVolume);
        s.Log.Info($"Platz für die Prüfkopie im Datenbank-Volume ({path}): {Text.Mb(free!.Value)} MB frei, {Text.Mb(needed)} MB nötig.");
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
