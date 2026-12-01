using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Docker;

namespace Klarix.Updater.Run;

// Plan D2 "self-update": after a successful app update, an updater older than the target pulls its own
// image of the target version, verifies it like the app image, moves its channel tag to it and starts a
// one-shot helper container from the NEW image that recreates the updater service. Never fails the app
// update: every problem is a log line with the manual command.
//
// The helper mounts the project folder at the SAME path as on the host and runs Compose with that path as
// project directory. Compose resolves the updater service's relative bind mounts (".:/project",
// "./backups") against it, so they point at the right host folders; from /project they would not (the
// path trap, which the app avoids with named volumes but the updater service itself has).
public sealed partial class SelfUpdate(UpdaterServices s)
{
    public const string HelperLabel = "com.klarix.updater.helper";
    public const string ManualHint = "docker compose pull updater && docker compose up -d updater";

    [GeneratedRegex(@"\A/(?:[A-Za-z0-9._@+-]+/?)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex LinuxPath();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,127}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VolumeName();

    public async Task TryStartAsync(ComposeContext compose, string targetVersion, BuildChannel targetChannel, string runId, CancellationToken ct = default)
    {
        var o = s.Options;
        if (!ReleaseOffers.TryParseVersion(o.OwnVersion, out var own) || !ReleaseOffers.TryParseVersion(targetVersion, out var target))
            return;
        if (!ReleaseOffers.IsNewer(target, targetChannel, own, o.OwnChannel) || Text.Bare(o.OwnVersion) == Text.Bare(targetVersion))
        {
            s.Log.Info($"Der Updater ({o.OwnVersion}) ist aktuell.");
            return;
        }
        try
        {
            var helper = await PrepareAsync(compose, targetVersion, runId, ct).ConfigureAwait(false);
            if (helper is null) return;
            await s.Docker.RunAsync(helper, ct).ConfigureAwait(false);
            // Only now: docker run --detach returned, so the container exists and runs. Its result (it may still give up,
            // e.g. when Compose plans something else) is read from the stopped container and logged by HelperReaper.
            s.Log.Info($"Selbstaktualisierung gestartet: der Hilfscontainer {helper.Name} ersetzt den Updater durch {targetVersion}, sobald er frei ist. " +
                       "Sein Ergebnis steht danach in diesem Log.");
        }
        catch (Exception ex) when (ex is DockerException or StepFailure)
        {
            s.Log.Warn($"Selbstaktualisierung des Updaters nicht möglich ({ex.Message}). Von Hand: {ManualHint}");
        }
    }

    public async Task<HelperContainer?> PrepareAsync(ComposeContext compose, string targetVersion, string runId, CancellationToken ct)
    {
        var o = s.Options;
        var self = compose.Self;
        var (repository, tag) = ComposeResolver.SplitReference(self.ConfigImage);
        if (!ReleaseOffers.TryChannelOfImageTag(tag, out _))
            return Skip($"das Updater-Image {self.ConfigImage} hat kein Kanal-Tag");
        var ownService = self.Labels.GetValueOrDefault(ComposeResolver.ServiceLabel);
        if (ownService is null || !UpdaterOptions.ServiceNamePattern().IsMatch(ownService))
            return Skip("der Compose-Dienst des Updaters ist unbekannt");
        if (!LinuxPath().IsMatch(compose.ProjectHostDirectory) || compose.ProjectHostDirectory.Contains("/../", StringComparison.Ordinal))
            return Skip("der Projektordner ist kein Linux-Pfad (Docker Desktop unter Windows)");
        var hostFiles = compose.HostFiles;
        if (hostFiles.Any(f => !LinuxPath().IsMatch(f) || !f.StartsWith(compose.ProjectHostDirectory.TrimEnd('/') + "/", StringComparison.Ordinal)))
            return Skip("die Compose-Dateien liegen nicht im Projektordner");
        var socket = self.Mounts.FirstOrDefault(m => m.Destination == o.DockerSocket && m.Type == "bind")?.Source;
        var stateVolume = self.Mounts.FirstOrDefault(m => m.Destination == o.StateDir && m.Type == "volume")?.Name;
        if (socket is null || stateVolume is null || !LinuxPath().IsMatch(socket) || !VolumeName().IsMatch(stateVolume))
            return Skip("Docker-Socket oder Zustandsvolume nicht gefunden");
        var identity = s.Identity();
        if (identity is null || identity.Uid == "0") return Skip("die eigene Benutzerkennung ist unbekannt");
        if (await SocketMountProblemAsync(compose, ownService, socket, ct).ConfigureAwait(false) is { } problem) return Skip(problem);

        var reference = repository + ":" + Text.Bare(targetVersion);
        s.Log.Info($"Lade das neue Updater-Image {reference} ...");
        await s.Docker.PullAsync(reference, ct).ConfigureAwait(false);
        var image = await s.Docker.InspectImageAsync(reference, ct).ConfigureAwait(false) ?? throw new DockerException("not_found");
        ImageChecks.Verify(image, repository, targetVersion, o.ExpectedImageSource, self.ImageId);
        await s.Docker.TagAsync(image.Id, repository + ":" + tag, ct).ConfigureAwait(false);

        return Helper(o, image.Id, compose.Project, ownService, compose.ProjectHostDirectory, hostFiles, socket, stateVolume, identity, runId);
    }

    // The helper recreates the updater with Compose and refuses when Compose would give it another mount than it has
    // now. The socket is the mount that differs in practice: Docker Desktop reports the host side of
    // /var/run/docker.sock as /run/host-services/docker.proxy.sock, while the Compose file (DOCKER_SOCKET, default
    // /var/run/docker.sock) names the other path. The same comparison is made here, for the socket only (the other
    // mounts of the updater service are relative to the project folder, which Compose resolves differently from
    // inside the updater; the helper compares those with the host path), so the reason reaches the log before a
    // helper is started and an image is pulled. Returns the reason, or null when the socket mount matches.
    private async Task<string?> SocketMountProblemAsync(ComposeContext compose, string ownService, string runningSource, CancellationToken ct)
    {
        var planned = await s.Docker.ComposeConfigAsync(compose.Target, ownService, ct).ConfigureAwait(false);
        var target = s.Options.DockerSocket.TrimEnd('/');
        var mount = planned.Mounts.FirstOrDefault(m => m.Type == "bind" && m.Target.TrimEnd('/') == target);
        if (mount?.Source is null)
            return $"Compose würde den Updater ohne den Docker-Socket ({s.Options.DockerSocket}) neu erstellen; prüfe den Eintrag volumes des Dienstes {ownService} in der Compose-Datei";
        if (ComposeResolver.SameHostPath(mount.Source, runningSource)) return null;
        return $"der Docker-Socket des Updaters ist auf dem Host als {runningSource} eingehängt, Compose würde ihn als {mount.Source} einhängen, " +
               $"und der Hilfscontainer würde die Ersetzung deshalb abbrechen. Trage in der .env DOCKER_SOCKET={runningSource} ein " +
               "(unter Docker Desktop ist das /run/host-services/docker.proxy.sock) und starte den Updater neu";
    }

    public static HelperContainer Helper(UpdaterOptions o, string imageId, string project, string service, string projectHostDir,
        IReadOnlyList<string> hostFiles, string socketSource, string stateVolume, OwnIdentity identity, string runId)
    {
        var command = new List<string> { "self-replace", "--project", project, "--service", service, "--project-dir", projectHostDir };
        foreach (var f in hostFiles) { command.Add("--file"); command.Add(f); }
        command.AddRange(["--lock", o.LockPath]);
        return new HelperContainer(
            Image: imageId,
            Name: project + "-updater-replace-" + runId[..8],
            Detach: true,
            User: identity.Uid + ":" + identity.Gid,
            GroupAdd: identity.Groups,
            Mounts:
            [
                "type=bind,src=" + socketSource + ",dst=" + o.DockerSocket,
                "type=bind,src=" + projectHostDir + ",dst=" + projectHostDir + ",readonly",
                "type=volume,src=" + stateVolume + ",dst=" + o.StateDir + ",readonly",
            ],
            Environment: new Dictionary<string, string> { ["HOME"] = "/tmp", ["DOCKER_CONFIG"] = "/tmp/.docker" },
            Labels: new Dictionary<string, string> { [HelperLabel] = "self-replace" },
            Entrypoint: o.ProgramPath,
            Command: command,
            Tmpfs: true,
            // Not --rm: the container stays after it exited so that HelperReaper can log what it said (a plain --rm loses
            // the reason a failed replacement gives up with).
            AutoRemove: false);
    }

    private HelperContainer? Skip(string why)
    {
        s.Log.Warn($"Selbstaktualisierung übersprungen: {why}. Von Hand: {ManualHint}");
        return null;
    }
}
