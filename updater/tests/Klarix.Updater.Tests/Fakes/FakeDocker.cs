using Klarix.Updater.Docker;

namespace Klarix.Updater.Tests.Fakes;

// A small Docker: containers, local images with tags, a registry to pull from, Compose "up" that recreates
// a service from the image its channel tag points at. Every call is recorded; any call can be made to fail.
public sealed class FakeDocker : IDocker
{
    public sealed class Container
    {
        public required string Id { get; init; }
        public required string Project { get; init; }
        public required string Service { get; init; }
        public required string ConfigImage { get; init; }
        public required string ImageId { get; set; }
        public bool Running { get; set; } = true;
        public int RestartCount { get; set; }
        public Dictionary<string, string> Labels { get; init; } = [];
        public List<MountInfo> Mounts { get; init; } = [];
        public Dictionary<string, string> Env { get; init; } = [];
        // docker create time; a restart (also a host reboot) keeps it, Compose's recreate makes a new container.
        public DateTime? Created { get; set; }

        public ContainerInfo Info() => new(Id, Project + "-" + Service + "-1", ConfigImage, ImageId, Running, RestartCount,
            new Dictionary<string, string>(Labels) { ["com.docker.compose.project"] = Project, ["com.docker.compose.service"] = Service },
            Mounts.ToList(), new Dictionary<string, string>(Env), Created);
    }

    // The daemon's clock for the creation time of containers made by ComposeUpAsync (the scenario sets its own clock).
    public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

    public bool Reachable { get; set; } = true;
    public Dictionary<string, Container> Containers { get; } = [];
    public Dictionary<string, ImageInfo> Images { get; } = [];
    public Dictionary<string, string> Tags { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ImageInfo> Registry { get; } = new(StringComparer.Ordinal);
    public List<string> Calls { get; } = [];
    public List<HelperContainer> Helpers { get; } = [];
    public ComposeServiceConfig ComposeConfig { get; set; } = new([]);
    // What Compose would create for one named service; every other service gets ComposeConfig.
    public Dictionary<string, ComposeServiceConfig> ComposeConfigByService { get; } = new(StringComparer.Ordinal);
    // Stopped helper containers (self-update): name -> exit code and the lines the container wrote.
    public sealed record StoppedHelper(string Id, string Name, int ExitCode, string Output, string Label);
    public List<StoppedHelper> StoppedHelpers { get; } = [];
    public int ProbeExit { get; set; }
    // Call name ("pull", "stop", "start", "tag", "compose_up", "compose_config", "rm", "run") -> exception to throw.
    public Dictionary<string, Func<Exception?>> FailOn { get; } = [];
    public Action<Container>? OnComposeUp { get; set; }
    private int _counter = 0x100;

    private void Call(string name, string detail)
    {
        Calls.Add(name + " " + detail);
        if (!Reachable) throw new DockerException("exit_1", "Cannot connect to the Docker daemon");
        if (FailOn.TryGetValue(name, out var f) && f() is { } ex) throw ex;
    }

    public string? Resolve(string reference) =>
        Images.ContainsKey(reference) ? reference : Tags.GetValueOrDefault(reference);

    public Task<string> ServerVersionAsync(CancellationToken ct = default)
    {
        Call("version", "");
        return Task.FromResult("29.1.0");
    }

    public Task<ContainerInfo?> InspectContainerAsync(string idOrName, CancellationToken ct = default)
    {
        Call("inspect", idOrName);
        var c = Containers.Values.FirstOrDefault(x => x.Id.StartsWith(idOrName, StringComparison.Ordinal));
        return Task.FromResult(c?.Info());
    }

    public Task<IReadOnlyList<string>> FindContainersAsync(string project, string service, CancellationToken ct = default)
    {
        Call("ps", project + "/" + service);
        return Task.FromResult<IReadOnlyList<string>>(Containers.Values.Where(c => c.Project == project && c.Service == service).Select(c => c.Id).ToList());
    }

    public Task<ImageInfo?> InspectImageAsync(string reference, CancellationToken ct = default)
    {
        Call("image_inspect", reference);
        return Task.FromResult(Resolve(reference) is { } id ? Images[id] with { RepoTags = Tags.Where(t => t.Value == id).Select(t => t.Key).ToList() } : null);
    }

    public Task PullAsync(string reference, CancellationToken ct = default)
    {
        Call("pull", reference);
        if (!Registry.TryGetValue(reference, out var image)) throw new DockerException("exit_1", "manifest unknown");
        Images[image.Id] = image;
        Tags[reference] = image.Id;
        return Task.CompletedTask;
    }

    public Task TagAsync(string source, string target, CancellationToken ct = default)
    {
        Call("tag", source + " " + target);
        Tags[target] = Resolve(source) ?? throw new DockerException("exit_1", "No such image");
        return Task.CompletedTask;
    }

    public Task RemoveImageAsync(string reference, CancellationToken ct = default)
    {
        Call("rm", reference);
        // Like the real "docker image rm <tag>": the last tag of an image takes the image with it unless a container
        // uses it (then the daemon refuses without -f); a tag next to others is only untagged.
        if (Tags.TryGetValue(reference, out var tagged))
        {
            var last = Tags.Count(t => t.Value == tagged) == 1;
            if (last && Containers.Values.Any(c => c.ImageId == tagged))
                throw new DockerException("exit_1", "conflict: unable to remove repository reference (must force) - container is using its referenced image");
            Tags.Remove(reference);
            if (last) Images.Remove(tagged);
            return Task.CompletedTask;
        }
        if (Images.ContainsKey(reference) && !Tags.ContainsValue(reference) && Containers.Values.All(c => c.ImageId != reference))
        {
            Images.Remove(reference);
            return Task.CompletedTask;
        }
        throw new DockerException("exit_1", "image is in use or referenced");
    }

    public Task StopAsync(string containerId, CancellationToken ct = default)
    {
        Call("stop", containerId);
        Containers[containerId].Running = false;
        return Task.CompletedTask;
    }

    public Task StartAsync(string containerId, CancellationToken ct = default)
    {
        Call("start", containerId);
        Containers[containerId].Running = true;
        return Task.CompletedTask;
    }

    public Task ComposeUpAsync(ComposeTarget target, string service, CancellationToken ct = default)
    {
        Call("compose_up", target.Project + "/" + service);
        var old = Containers.Values.Single(c => c.Project == target.Project && c.Service == service);
        Containers.Remove(old.Id);
        var id = (_counter++).ToString("x4") + new string('c', 60);
        // Like the real Compose: the new container's labels record the project directory and the compose files
        // exactly as the call named them (with the updater's "--project-directory /project" these are paths
        // inside the updater, not the host's).
        var labels = new Dictionary<string, string>(old.Labels)
        {
            ["com.docker.compose.project.working_dir"] = target.ProjectDirectory,
            ["com.docker.compose.project.config_files"] = string.Join(",", target.Files),
        };
        var fresh = new Container
        {
            Id = id, Project = old.Project, Service = old.Service, ConfigImage = old.ConfigImage,
            ImageId = Tags[old.ConfigImage], Labels = labels, Mounts = old.Mounts, Env = old.Env, Created = Now(),
        };
        Containers[id] = fresh;
        OnComposeUp?.Invoke(fresh);
        return Task.CompletedTask;
    }

    public Task<ComposeServiceConfig> ComposeConfigAsync(ComposeTarget target, string service, CancellationToken ct = default)
    {
        Call("compose_config", target.Project + "/" + service);
        return Task.FromResult(ComposeConfigByService.GetValueOrDefault(service) ?? ComposeConfig);
    }

    public Task<int> RunAsync(HelperContainer helper, CancellationToken ct = default)
    {
        Call("run", string.Join(" ", helper.Command));
        Helpers.Add(helper);
        return Task.FromResult(helper.Command.FirstOrDefault() == "probe-reboot" ? ProbeExit : 0);
    }

    // Attached helpers whose output is read (the "db" verbs): the test answers for the container. Unset: exit 0, no output.
    public Func<HelperContainer, HelperOutput>? OnRunCaptured { get; set; }
    // Containers by name that are still running (a helper left by a stopped updater); WaitContainer answers by this.
    public HashSet<string> RunningNamed { get; } = new(StringComparer.Ordinal);
    // When set, waiting for a running named container ends with it stopped (it finished in time); otherwise it times out.
    public bool NamedFinishWhenWaited { get; set; } = true;

    public Task<HelperOutput> RunCapturedAsync(HelperContainer helper, TimeSpan timeout, CancellationToken ct = default)
    {
        Call("run_captured", string.Join(" ", helper.Command));
        Helpers.Add(helper);
        return Task.FromResult(OnRunCaptured?.Invoke(helper) ?? new HelperOutput(0, "", ""));
    }

    public Task<bool> WaitContainerAsync(string name, TimeSpan timeout, CancellationToken ct = default)
    {
        Call("wait", name);
        if (!RunningNamed.Contains(name)) return Task.FromResult(true);
        if (NamedFinishWhenWaited) RunningNamed.Remove(name);
        return Task.FromResult(!RunningNamed.Contains(name));
    }

    public Task RemoveContainerForcedAsync(string name, CancellationToken ct = default)
    {
        Call("rm_forced", name);
        RunningNamed.Remove(name);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FinishedHelper>> FindFinishedHelpersAsync(string label, CancellationToken ct = default)
    {
        Call("ps_helpers", label);
        return Task.FromResult<IReadOnlyList<FinishedHelper>>(StoppedHelpers.Where(h => h.Label == label)
            .Select(h => new FinishedHelper(h.Id, h.Name, h.ExitCode)).ToList());
    }

    public Task<string> LogsAsync(string containerId, int tail, CancellationToken ct = default)
    {
        Call("logs", containerId);
        return Task.FromResult(StoppedHelpers.Single(h => h.Id == containerId).Output);
    }

    public Task RemoveContainerAsync(string containerId, CancellationToken ct = default)
    {
        Call("rm_container", containerId);
        StoppedHelpers.RemoveAll(h => h.Id == containerId);
        return Task.CompletedTask;
    }

    public Container App(string project = "klarix", string service = "klarix") =>
        Containers.Values.Single(c => c.Project == project && c.Service == service);
}
