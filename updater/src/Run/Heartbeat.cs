using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Run;

// /update/updater.json, rewritten every 30 seconds: the app shows one-click only while it is
// younger than 90 seconds, speaks its protocol and says "ready". Readiness is the part of the pre-flight that
// does not depend on a request (Docker, app container, channel tag, project folder, mounts, where the helper container
// finds the data and the backups), refreshed
// every few minutes and after every run, so the admin sees "not ready" with its reason before clicking.
public sealed class Heartbeat(UpdaterServices s)
{
    private readonly object _gate = new();
    private bool _dockerOk;
    private string _project = "klarix";
    private string _channelTag = ReleaseOffers.ImageTagOf(s.Options.OwnChannel);
    private bool _ready;
    private string? _notReadyCode = Codes.NotResponding;

    public bool Ready { get { lock (_gate) return _ready; } }
    public string? NotReadyCode { get { lock (_gate) return _notReadyCode; } }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        bool dockerOk = false, ready = false;
        string? code = null, project = null, channelTag = null;
        try
        {
            code = ConfigurationCode(s.Options.ConfigurationError);
            await s.Docker.ServerVersionAsync(ct).ConfigureAwait(false);
            dockerOk = true;
            var compose = await ComposeResolver.ResolveAsync(s.Docker, s.Fs, s.Options, s.Hostname, ct).ConfigureAwait(false);
            project = compose.Project;
            channelTag = compose.ChannelTag;
            var planned = await s.Docker.ComposeConfigAsync(compose.Target, compose.AppService, ct).ConfigureAwait(false);
            if (MountComparer.FirstDifference(planned, compose.App.Mounts) is not null) code ??= Codes.MountsDiffer;
            try { DataMounts.Resolve(compose, s.Options); }
            catch (DatabaseException ex)
            {
                code ??= Codes.DbUnreachable;
                s.Log.Warn($"Updater nicht bereit: {Codes.DbUnreachable} ({ex.Reason}).");
            }
            ready = code is null;
        }
        catch (DockerException ex)
        {
            code ??= dockerOk ? Codes.ProjectMismatch : Codes.DockerUnreachable;
            s.Log.Warn($"Updater nicht bereit: {code} ({ex.Reason}).");
        }
        catch (StepFailure f)
        {
            code ??= f.Code;
            s.Log.Warn($"Updater nicht bereit: {f.Code} [{string.Join(", ", f.Params)}].");
        }
        catch (IOException ex)
        {
            code ??= Codes.ProjectMismatch;
            s.Log.Warn($"Updater nicht bereit: {code} ({ex.Message}).");
        }

        lock (_gate)
        {
            var changed = ready != _ready || code != _notReadyCode;
            _dockerOk = dockerOk;
            _ready = ready;
            _notReadyCode = ready ? null : code;
            if (project is not null && UpdaterOptions.ServiceNamePattern().IsMatch(project)) _project = project;
            if (channelTag is not null) _channelTag = channelTag;
            if (changed && ready) s.Log.Info($"Updater bereit: Projekt {_project}, Dienst {s.Options.AppService}, Kanal-Tag {_channelTag}.");
        }
    }

    // A setting the updater could not use makes it "not ready" with the code closest to the cause.
    internal static string? ConfigurationCode(string? problems) => problems switch
    {
        null => null,
        _ when problems.Contains("KLARIX_SERVICE", StringComparison.Ordinal) => Codes.ProjectMismatch,
        _ when problems.Contains("UPDATER_IMAGE_REPOSITORY", StringComparison.Ordinal) => Codes.ImagePinned,
        _ when problems.Contains("version.txt", StringComparison.Ordinal) => Codes.NotResponding,
        _ => null,
    };

    public UpdaterHeartbeat Build()
    {
        lock (_gate)
            return new UpdaterHeartbeat(UpdateProtocol.Version, UpdateProtocol.Version, s.Options.OwnVersion, s.Clock.UtcNow,
                _dockerOk, _project, s.Options.AppService, _channelTag, _ready, _ready ? null : _notReadyCode ?? Codes.NotResponding);
    }

    public void Write()
    {
        try { s.Fs.WriteAtomic(s.Options.HeartbeatPath, Serialize(Build())); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            s.Log.Error("Lebenszeichen nicht schreibbar: " + ex.Message);
        }
    }
}
