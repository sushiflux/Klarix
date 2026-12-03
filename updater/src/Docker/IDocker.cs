using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Klarix.Updater.Docker;

public sealed record MountInfo(string Type, string? Source, string Destination, string? Name);

public sealed record ContainerInfo(
    string Id,
    string Name,
    string ConfigImage,             // the reference the container was created from ("ghcr.io/sushiflux/klarix:nightly")
    string ImageId,                 // sha256:<64 hex>
    bool Running,
    int RestartCount,
    IReadOnlyDictionary<string, string> Labels,
    IReadOnlyList<MountInfo> Mounts,
    IReadOnlyDictionary<string, string> Environment,    // parsed Config.Env; may hold secrets: never logged
    // When the container was created (docker create, also the "Recreate" of Compose). A restart, also after a
    // host reboot, keeps it. Null when Docker reports none that can be read.
    DateTime? Created = null);

public sealed record ImageInfo(
    string Id,
    IReadOnlyList<string> RepoTags,
    IReadOnlyList<string> RepoDigests,
    IReadOnlyDictionary<string, string> Labels);

// What Compose would create for one service (docker compose config), reduced to its mounts.
public sealed record ComposeMount(string Type, string? Source, string Target);

public sealed record ComposeServiceConfig(IReadOnlyList<ComposeMount> Mounts);

// How to call Compose for the project: project name, project directory and the compose files, all as
// the Compose client in the calling container sees them.
public sealed record ComposeTarget(string Project, string ProjectDirectory, IReadOnlyList<string> Files, IReadOnlyList<string> Profiles);

// A throwaway container started by the updater (reboot probe, self-update helper). Every member becomes
// one argument of "docker run"; nothing is a shell string.
public sealed record HelperContainer(
    string Image,
    string? Name,
    bool Detach,
    string User,
    IReadOnlyList<string> GroupAdd,
    IReadOnlyList<string> Mounts,      // values of --mount
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyDictionary<string, string> Labels,
    string Entrypoint,
    IReadOnlyList<string> Command,
    bool Tmpfs,
    // False for a helper whose output must outlive it (the self-update helper: its result is read from the exited
    // container and the container removed afterwards, see HelperReaper). Everything else removes itself.
    bool AutoRemove = true);

// A helper container that has stopped: what the updater needs to read its result and remove it.
public sealed record FinishedHelper(string Id, string Name, int ExitCode);

// What an attached helper container (the "db" verbs) printed, and its exit code (125-127: docker itself could not run it).
public sealed record HelperOutput(int ExitCode, string Stdout, string Stderr);

// A docker call failed. Reason is a short, language-neutral token for the error params ("exit_1",
// "timeout", "not_found"); Detail is the tool's own error output (stderr, never stdout: inspect and
// compose config print environment values).
public sealed class DockerException(string reason, string? detail = null) : Exception($"docker: {reason}")
{
    public string Reason { get; } = reason;
    public string? Detail { get; } = detail;
}

public interface IDocker
{
    Task<string> ServerVersionAsync(CancellationToken ct = default);
    Task<ContainerInfo?> InspectContainerAsync(string idOrName, CancellationToken ct = default);
    Task<IReadOnlyList<string>> FindContainersAsync(string project, string service, CancellationToken ct = default);
    Task<ImageInfo?> InspectImageAsync(string reference, CancellationToken ct = default);
    Task PullAsync(string reference, CancellationToken ct = default);
    Task TagAsync(string source, string target, CancellationToken ct = default);
    Task RemoveImageAsync(string reference, CancellationToken ct = default);
    Task StopAsync(string containerId, CancellationToken ct = default);
    Task StartAsync(string containerId, CancellationToken ct = default);
    Task ComposeUpAsync(ComposeTarget target, string service, CancellationToken ct = default);
    Task<ComposeServiceConfig> ComposeConfigAsync(ComposeTarget target, string service, CancellationToken ct = default);
    // Runs a helper container; returns its exit code (attached) or 0 once it was started (detached).
    Task<int> RunAsync(HelperContainer helper, CancellationToken ct = default);
    // Runs an attached helper container and returns what it printed. A timeout or a docker CLI that cannot start throws;
    // any exit code of the container is returned. The container may outlive a timeout (see SettleLeftoverHelperAsync).
    Task<HelperOutput> RunCapturedAsync(HelperContainer helper, TimeSpan timeout, CancellationToken ct = default);
    // Waits until the named container has stopped (no error when there is none); false when it still runs after `timeout`.
    Task<bool> WaitContainerAsync(string name, TimeSpan timeout, CancellationToken ct = default);
    // Removes the named container, a running one included (docker rm --force); no error when there is none.
    Task RemoveContainerForcedAsync(string name, CancellationToken ct = default);
    // Stopped containers that carry the label (key=value), with their exit code. Running ones are not listed.
    Task<IReadOnlyList<FinishedHelper>> FindFinishedHelpersAsync(string label, CancellationToken ct = default);
    // The last lines (at most `tail`) a stopped container wrote, stdout and stderr together.
    Task<string> LogsAsync(string containerId, int tail, CancellationToken ct = default);
    Task RemoveContainerAsync(string containerId, CancellationToken ct = default);
}
