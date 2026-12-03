using System;
using System.Collections.Generic;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Release;

namespace Klarix.Updater.Run;

// The updater's own process identity (for the self-update helper, which runs as the same user with the
// same supplementary groups, i.e. the Docker socket's group).
public sealed record OwnIdentity(string Uid, string Gid, IReadOnlyList<string> Groups);

// Everything a run talks to. All of it is an interface or a value, so the tests run the complete state
// machine with fakes.
public sealed record UpdaterServices(
    UpdaterOptions Options,
    IDocker Docker,
    IDataStore Data,
    IReleaseSource Source,
    IAppProbe Probe,
    IFileSystem Fs,
    IClock Clock,
    RunLog Log,
    string Hostname,
    Func<OwnIdentity?> Identity)
{
    public StatusWriter Status { get; } = new(Fs, Clock, Options, Log);
    public HealthWatcher Health { get; } = new(Docker, Probe, Clock, Options);
}

// What one run learns step by step.
public sealed class RunContext(UpdateRequest request, RunStatus status)
{
    public UpdateRequest Request { get; } = request;
    public RunStatus Status { get; } = status;
    public string RunId => Request.Id;
    public BuildChannel TargetChannel { get; } = ReleaseOffers.TryParseChannelName(request.TargetChannel, out var c) ? c : BuildChannel.Release;

    public ComposeContext? Compose { get; set; }
    public string? RunningVersion { get; set; }
    public BuildChannel? RunningChannel { get; set; }
    public string? OldImageId { get; set; }
    public string? NewImageId { get; set; }
    public string? NewImageReference { get; set; }
    // Where the helper container finds klarix.db and /backups (pre-flight), and the size of klarix.db plus its -wal.
    public DataStoreTarget? Data { get; set; }
    public long DatabaseSize { get; set; }
    public Fingerprint? Before { get; set; }
    public RollbackState? Rollback { get; set; }

    // Where the run left the forward path, for the choice of the end state.
    public string? FailedStep { get; set; }
}
