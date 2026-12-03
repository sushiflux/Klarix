using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Docker;

// IDocker over the official docker CLI and its Compose plugin. Every call is one child process with an
// argument list and the docker-only environment of the options (no database variable, no inherited
// environment). Output of inspect and compose config may contain environment values (passwords): it is
// parsed in memory and never logged; only stderr goes into error details.
public sealed partial class DockerCli(IProcessRunner runner, IReadOnlyDictionary<string, string> environment, string program = DockerCli.DefaultProgram) : IDocker
{
    // Copied from the official docker:cli image (updater/Dockerfile).
    public const string DefaultProgram = "/usr/local/bin/docker";

    private static readonly TimeSpan Short = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Pull = TimeSpan.FromMinutes(30);
    // The longest one "compose up" may run. The Compose CLI is a child of the updater and dies with it, so a container
    // the updater recreates is created at most this long after the step that started the call (Recovery relies on it).
    // Declared before Compose: static fields are initialised in this order.
    public static readonly TimeSpan ComposeTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Compose = ComposeTimeout;

    private async Task<ProcessResult> Run(IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct, int maxOutput = 4 * 1024 * 1024)
    {
        var result = await runner.RunAsync(new ProcessSpec(program, args, environment, timeout, maxOutput), ct).ConfigureAwait(false);
        return result;
    }

    private static DockerException Failure(ProcessResult r) =>
        new(r.TimedOut ? "timeout" : r.ExitCode == -1 ? "not_started" : "exit_" + r.ExitCode.ToString(CultureInfo.InvariantCulture), r.Stderr);

    private async Task<ProcessResult> RunOk(IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct)
    {
        var r = await Run(args, timeout, ct).ConfigureAwait(false);
        if (!r.Ok) throw Failure(r);
        return r;
    }

    public async Task<string> ServerVersionAsync(CancellationToken ct = default)
    {
        var r = await RunOk(["version", "--format", "{{.Server.Version}}"], Short, ct).ConfigureAwait(false);
        var version = r.Stdout.Trim();
        if (version.Length == 0) throw new DockerException("no_server", r.Stderr);
        return version;
    }

    public async Task<ContainerInfo?> InspectContainerAsync(string idOrName, CancellationToken ct = default)
    {
        var r = await Run(["container", "inspect", "--", idOrName], Short, ct).ConfigureAwait(false);
        if (!r.Ok)
        {
            if (!r.TimedOut && r.Stderr.Contains("No such", StringComparison.OrdinalIgnoreCase)) return null;
            throw Failure(r);
        }
        return ParseContainer(r.Stdout);
    }

    public async Task<IReadOnlyList<string>> FindContainersAsync(string project, string service, CancellationToken ct = default)
    {
        var r = await RunOk(["ps", "--all", "--quiet", "--no-trunc",
            "--filter", "label=com.docker.compose.project=" + project,
            "--filter", "label=com.docker.compose.service=" + service], Short, ct).ConfigureAwait(false);
        return r.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public async Task<ImageInfo?> InspectImageAsync(string reference, CancellationToken ct = default)
    {
        var r = await Run(["image", "inspect", "--", reference], Short, ct).ConfigureAwait(false);
        if (!r.Ok)
        {
            if (!r.TimedOut && r.Stderr.Contains("No such", StringComparison.OrdinalIgnoreCase)) return null;
            throw Failure(r);
        }
        return ParseImage(r.Stdout);
    }

    public Task PullAsync(string reference, CancellationToken ct = default) =>
        RunOk(["pull", "--quiet", "--", reference], Pull, ct);

    public Task TagAsync(string source, string target, CancellationToken ct = default) =>
        RunOk(["tag", source, target], Short, ct);

    public Task RemoveImageAsync(string reference, CancellationToken ct = default) =>
        RunOk(["image", "rm", "--", reference], Short, ct);

    public Task StopAsync(string containerId, CancellationToken ct = default) =>
        RunOk(["stop", "--time", "30", "--", containerId], TimeSpan.FromMinutes(2), ct);

    public Task StartAsync(string containerId, CancellationToken ct = default) =>
        RunOk(["start", "--", containerId], Short, ct);

    public Task ComposeUpAsync(ComposeTarget target, string service, CancellationToken ct = default) =>
        RunOk([.. ComposeArgs(target), "up", "--detach", "--no-deps", "--force-recreate", "--pull", "never", "--", service], Compose, ct);

    public async Task<ComposeServiceConfig> ComposeConfigAsync(ComposeTarget target, string service, CancellationToken ct = default)
    {
        var r = await RunOk([.. ComposeArgs(target), "config", "--format", "json"], Short, ct).ConfigureAwait(false);
        return ParseComposeConfig(r.Stdout, service);
    }

    public async Task<int> RunAsync(HelperContainer helper, CancellationToken ct = default)
    {
        var r = await Run(RunArgs(helper), helper.Detach ? Short : TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        if (r.TimedOut || r.ExitCode == -1) throw Failure(r);
        if (helper.Detach && r.ExitCode != 0) throw Failure(r);
        return r.ExitCode;
    }

    public async Task<HelperOutput> RunCapturedAsync(HelperContainer helper, TimeSpan timeout, CancellationToken ct = default)
    {
        if (helper.Detach) throw new DockerException("bad_helper", "A captured helper runs attached.");
        var r = await Run(RunArgs(helper), timeout, ct, maxOutput: 64 * 1024).ConfigureAwait(false);
        if (r.TimedOut || r.ExitCode == -1) throw Failure(r);
        return new HelperOutput(r.ExitCode, r.Stdout, r.Stderr);
    }

    public async Task<bool> WaitContainerAsync(string name, TimeSpan timeout, CancellationToken ct = default)
    {
        RequireContainerName(name);
        var r = await Run(["wait", "--", name], timeout, ct).ConfigureAwait(false);
        if (r.TimedOut) return false;
        if (r.Ok || r.Stderr.Contains("No such container", StringComparison.OrdinalIgnoreCase)) return true;
        throw Failure(r);
    }

    public async Task RemoveContainerForcedAsync(string name, CancellationToken ct = default)
    {
        RequireContainerName(name);
        var r = await Run(["rm", "--force", "--", name], Short, ct).ConfigureAwait(false);
        if (r.Ok || (!r.TimedOut && r.Stderr.Contains("No such container", StringComparison.OrdinalIgnoreCase))) return;
        throw Failure(r);
    }

    // Names of the updater's own helper containers ("<project>-updater-db"): never an option, never a path.
    private static void RequireContainerName(string name)
    {
        if (!HelperName().IsMatch(name)) throw new DockerException("bad_container_name");
    }

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9_.-]{0,127}\z", RegexOptions.CultureInvariant)]
    private static partial Regex HelperName();

    public async Task<IReadOnlyList<FinishedHelper>> FindFinishedHelpersAsync(string label, CancellationToken ct = default)
    {
        var r = await RunOk(["ps", "--all", "--no-trunc", "--filter", "label=" + label, "--filter", "status=exited",
            "--format", "{{.ID}}\t{{.Names}}\t{{.Status}}"], Short, ct).ConfigureAwait(false);
        return ParseFinishedHelpers(r.Stdout);
    }

    public async Task<string> LogsAsync(string containerId, int tail, CancellationToken ct = default)
    {
        RequireContainerId(containerId);
        var r = await RunOk(["logs", "--tail", tail.ToString(CultureInfo.InvariantCulture), "--", containerId], Short, ct).ConfigureAwait(false);
        // A container's stderr arrives on the CLI's stderr: both belong to the result.
        return r.Stdout + r.Stderr;
    }

    public Task RemoveContainerAsync(string containerId, CancellationToken ct = default)
    {
        RequireContainerId(containerId);
        return RunOk(["rm", "--", containerId], Short, ct);
    }

    // The id comes from "docker ps --no-trunc" (hex); anything else could be read as an option.
    private static void RequireContainerId(string containerId)
    {
        if (containerId.Length == 0 || !containerId.All(char.IsAsciiHexDigitLower)) throw new DockerException("bad_container_id");
    }

    // One line per container: "<id><TAB><name><TAB>Exited (1) 3 minutes ago".
    internal static List<FinishedHelper> ParseFinishedHelpers(string output)
    {
        var list = new List<FinishedHelper>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length < 3) continue;
            var m = ExitedStatus().Match(parts[2]);
            if (!m.Success) continue;
            list.Add(new FinishedHelper(parts[0], parts[1], int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)));
        }
        return list;
    }

    [GeneratedRegex(@"\AExited \(([0-9]{1,3})\)", RegexOptions.CultureInvariant)]
    private static partial Regex ExitedStatus();

    // The global Compose arguments: project name, project directory, every compose file, profiles.
    public static List<string> ComposeArgs(ComposeTarget target)
    {
        var args = new List<string> { "compose", "--project-name", target.Project, "--project-directory", target.ProjectDirectory };
        foreach (var file in target.Files) { args.Add("--file"); args.Add(file); }
        foreach (var profile in target.Profiles) { args.Add("--profile"); args.Add(profile); }
        return args;
    }

    public static List<string> RunArgs(HelperContainer h)
    {
        var args = new List<string> { "run" };
        if (h.AutoRemove) args.Add("--rm");
        args.AddRange(["--pull", "never"]);
        if (h.Detach) args.Add("--detach");
        if (h.Name is not null) { args.Add("--name"); args.Add(h.Name); }
        args.AddRange(["--network", "none", "--read-only", "--cap-drop", "ALL", "--security-opt", "no-new-privileges:true"]);
        args.AddRange(["--user", h.User]);
        foreach (var g in h.GroupAdd) { args.Add("--group-add"); args.Add(g); }
        if (h.Tmpfs) { args.Add("--tmpfs"); args.Add("/tmp"); }
        foreach (var m in h.Mounts) { args.Add("--mount"); args.Add(m); }
        foreach (var (k, v) in h.Environment) { args.Add("--env"); args.Add(k + "=" + v); }
        foreach (var (k, v) in h.Labels) { args.Add("--label"); args.Add(k + "=" + v); }
        args.Add("--entrypoint"); args.Add(h.Entrypoint);
        args.Add(h.Image);
        args.AddRange(h.Command);
        return args;
    }

    // ── Parsing ───────────────────────────────────────────────

    internal static ContainerInfo ParseContainer(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var c = FirstOf(doc.RootElement);
        var config = Obj(c, "Config");
        var state = Obj(c, "State");
        var mounts = new List<MountInfo>();
        if (c.TryGetProperty("Mounts", out var ms) && ms.ValueKind == JsonValueKind.Array)
            foreach (var m in ms.EnumerateArray())
                mounts.Add(new MountInfo(Str(m, "Type") ?? "", Str(m, "Source"), Str(m, "Destination") ?? "", Str(m, "Name")));

        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        if (config is { } cfg && cfg.TryGetProperty("Env", out var e) && e.ValueKind == JsonValueKind.Array)
            foreach (var item in e.EnumerateArray())
                if (item.GetString() is { } kv && kv.IndexOf('=') is var i and > 0)
                    env[kv[..i]] = kv[(i + 1)..];

        return new ContainerInfo(
            Str(c, "Id") ?? throw new DockerException("bad_inspect"),
            (Str(c, "Name") ?? "").TrimStart('/'),
            config is { } cf ? Str(cf, "Image") ?? "" : "",
            Str(c, "Image") ?? "",
            state is { } s && s.TryGetProperty("Running", out var run) && run.ValueKind == JsonValueKind.True,
            c.TryGetProperty("RestartCount", out var rc) && rc.TryGetInt32(out var n) ? n : 0,
            config is { } cl ? Labels(cl) : new Dictionary<string, string>(),
            mounts,
            env,
            ParseCreated(Str(c, "Created")));
    }

    // "Created" of docker inspect: RFC 3339 with up to nine fraction digits ("2026-12-01T14:05:00.123456789Z").
    // .NET reads at most seven, so the rest is cut off. The zero time and anything unreadable give null.
    internal static DateTime? ParseCreated(string? value)
    {
        if (value is null || CreatedPattern().Match(value) is not { Success: true } m) return null;
        var fraction = m.Groups[2].Success ? m.Groups[2].Value[..Math.Min(8, m.Groups[2].Value.Length)] : "";
        if (!DateTimeOffset.TryParse(m.Groups[1].Value + fraction + m.Groups[3].Value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var parsed)) return null;
        var utc = parsed.UtcDateTime;
        return utc.Year <= 1 ? null : utc;
    }

    [GeneratedRegex(@"\A([0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2})(\.[0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreatedPattern();

    internal static ImageInfo ParseImage(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var i = FirstOf(doc.RootElement);
        var config = Obj(i, "Config");
        return new ImageInfo(
            Str(i, "Id") ?? throw new DockerException("bad_inspect"),
            Strings(i, "RepoTags"),
            Strings(i, "RepoDigests"),
            config is { } c ? Labels(c) : new Dictionary<string, string>());
    }

    // services.<service>.volumes of "docker compose config --format json", with named volumes resolved to
    // their real names (top-level volumes.<key>.name, which Compose fills in: "<project>_<key>").
    internal static ComposeServiceConfig ParseComposeConfig(string json, string service)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (Obj(root, "services") is not { } services || Obj(services, service) is not { } svc)
            throw new DockerException("service_missing");

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Obj(root, "volumes") is { } volumes)
            foreach (var v in volumes.EnumerateObject())
                names[v.Name] = v.Value.ValueKind == JsonValueKind.Object && Str(v.Value, "name") is { } real ? real : v.Name;

        var mounts = new List<ComposeMount>();
        if (svc.TryGetProperty("volumes", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var m in list.EnumerateArray())
            {
                var type = Str(m, "type") ?? "";
                var source = Str(m, "source");
                if (type == "volume" && source is not null && names.TryGetValue(source, out var real)) source = real;
                mounts.Add(new ComposeMount(type, source, Str(m, "target") ?? ""));
            }
        return new ComposeServiceConfig(mounts);
    }

    private static JsonElement FirstOf(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0) return root[0];
        if (root.ValueKind == JsonValueKind.Object) return root;
        throw new DockerException("bad_inspect");
    }

    private static JsonElement? Obj(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<string> Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
            : [];

    private static Dictionary<string, string> Labels(JsonElement config)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        if (config.TryGetProperty("Labels", out var l) && l.ValueKind == JsonValueKind.Object)
            foreach (var p in l.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String) labels[p.Name] = p.Value.GetString()!;
        return labels;
    }
}
