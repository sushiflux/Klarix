using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;

namespace Klarix.Updater.Docker;

// Where the app runs and how to recreate it, found from the running containers:
// the updater's own container gives the Compose project and the host folder behind /project; the app
// container (same project, service KLARIX_SERVICE) gives the compose files, the image and its channel tag.
public sealed record ComposeContext(
    string Project,
    string AppService,
    string AppContainerId,
    ContainerInfo App,
    string ImageRepository,         // the app image without tag ("ghcr.io/sushiflux/klarix")
    string ChannelTag,              // latest | beta | nightly
    BuildChannel InstallChannel,
    ContainerInfo Self,
    string ProjectHostDirectory,    // the host folder mounted at /project
    IReadOnlyList<string> HostFiles,
    ComposeTarget Target)           // the compose call as the updater makes it (/project/...)
{
    public string ChannelImage => ImageRepository + ":" + ChannelTag;
    public string RollbackImage => ImageRepository + ":" + ComposeResolver.RollbackTag;
}

public static partial class ComposeResolver
{
    public const string RollbackTag = "klarix-rollback";
    public const string ProjectLabel = "com.docker.compose.project";
    public const string ServiceLabel = "com.docker.compose.service";
    public const string WorkingDirLabel = "com.docker.compose.project.working_dir";
    public const string ConfigFilesLabel = "com.docker.compose.project.config_files";

    // "repo[:port]/path:tag" -> (repo, tag). A digest reference or a reference without tag has no tag.
    public static (string Repository, string? Tag) SplitReference(string reference)
    {
        if (reference.Contains('@')) return (reference[..reference.IndexOf('@')], null);
        var slash = reference.LastIndexOf('/');
        var colon = reference.LastIndexOf(':');
        return colon > slash ? (reference[..colon], reference[(colon + 1)..]) : (reference, null);
    }

    // The container the updater runs in: Docker sets the hostname to the short container id unless the
    // compose file sets another hostname.
    public static async Task<ContainerInfo> InspectSelfAsync(IDocker docker, string hostname, CancellationToken ct)
    {
        var self = await docker.InspectContainerAsync(hostname, ct).ConfigureAwait(false);
        if (self is null || !self.Labels.ContainsKey(ProjectLabel))
            throw StepFailure.WithDetail(Codes.ProjectMismatch,
                "The updater's own container was not found by its hostname, or it is not part of a Compose project. Do not set a hostname for the updater service.");
        return self;
    }

    public static async Task<ComposeContext> ResolveAsync(IDocker docker, IFileSystem fs, UpdaterOptions options, string hostname, CancellationToken ct)
    {
        var self = await InspectSelfAsync(docker, hostname, ct).ConfigureAwait(false);
        var project = self.Labels[ProjectLabel];

        var ids = await docker.FindContainersAsync(project, options.AppService, ct).ConfigureAwait(false);
        if (ids.Count != 1)
            throw StepFailure.WithDetail(Codes.ProjectMismatch,
                $"Expected exactly one container of service '{options.AppService}' in Compose project '{project}', found {ids.Count}.");
        var app = await docker.InspectContainerAsync(ids[0], ct).ConfigureAwait(false)
                  ?? throw StepFailure.WithDetail(Codes.ProjectMismatch, "The app container disappeared while it was inspected.");

        // The image must be ours, addressed by a channel tag (the installation's channel).
        var (repository, tag) = SplitReference(app.ConfigImage);
        if (!string.Equals(repository, options.ImageRepository, StringComparison.Ordinal) || !ReleaseOffers.TryChannelOfImageTag(tag, out var channel))
            throw StepFailure.WithDetail(Codes.ImagePinned,
                $"The app container runs '{app.ConfigImage}'; expected {options.ImageRepository}:latest, :beta or :nightly.", app.ConfigImage);

        // The project folder: what Compose recorded as working directory must be what is mounted at /project.
        // Two forms of that label are right:
        //   - the host folder (the app was created by "docker compose up" on the host): it must be the folder
        //     mounted at /project now, and that pairing is recorded (ProjectBinding);
        //   - the updater's own path (the app was last recreated by this updater, which calls Compose with
        //     --project-directory /project, so Compose wrote "/project" into the label): the host folder is no
        //     longer in the label, so the folder mounted now must be the one recorded earlier for this project.
        // Either way the Compose project and service labels (found above) and the compose files below must fit.
        var workingDir = app.Labels.GetValueOrDefault(WorkingDirLabel);
        var projectMount = self.Mounts.FirstOrDefault(m => m.Destination == options.ProjectDir && m.Type == "bind");
        if (workingDir is null || projectMount?.Source is null)
            throw StepFailure.WithDetail(Codes.ProjectMismatch,
                $"Compose working directory of the app: '{workingDir ?? "-"}'; mounted at {options.ProjectDir}: '{projectMount?.Source ?? "-"}'.");
        var hostFolder = projectMount.Source;
        var recreatedByUpdater = SameHostPath(workingDir, options.ProjectDir) && !SameHostPath(workingDir, hostFolder);
        if (recreatedByUpdater)
        {
            var recorded = ProjectBinding.Read(fs, options);
            if (recorded is null || recorded.Project != project || !SameHostPath(recorded.HostDirectory, hostFolder))
                throw StepFailure.WithDetail(Codes.ProjectMismatch,
                    $"The app was recreated by an updater (Compose working directory '{workingDir}'), and this updater has no record that " +
                    $"the folder mounted at {options.ProjectDir} ('{hostFolder}') is the folder of project '{project}'. " +
                    $"Run 'docker compose up -d --force-recreate {options.AppService}' once in the project folder on the host.");
        }
        else if (!SameHostPath(workingDir, hostFolder))
            throw StepFailure.WithDetail(Codes.ProjectMismatch,
                $"Compose working directory of the app: '{workingDir}'; mounted at {options.ProjectDir}: '{hostFolder}'.");
        else
            ProjectBinding.Remember(fs, options, project, hostFolder);

        var labelFiles = (app.Labels.GetValueOrDefault(ConfigFilesLabel) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (labelFiles.Count == 0)
            throw StepFailure.WithDetail(Codes.ProjectMismatch, "The app container carries no compose file label.");
        var files = new List<string>();
        var hostFiles = new List<string>();
        foreach (var labelFile in labelFiles)
        {
            var relative = RelativeTo(workingDir, labelFile);
            if (relative is null)
                throw StepFailure.WithDetail(Codes.ProjectMismatch, $"The compose file '{labelFile}' is outside the project folder '{workingDir}'.");
            var inside = options.ProjectDir.TrimEnd('/') + "/" + relative;
            if (!fs.FileExists(inside) || fs.IsSymlink(inside))
                throw StepFailure.WithDetail(Codes.ProjectMismatch, $"The compose file '{relative}' is missing in {options.ProjectDir}.");
            files.Add(inside);
            // The host path of the file (the self-update helper needs it): the label itself, unless the label holds
            // the updater's path, then the host folder of the mount plus the same relative path.
            hostFiles.Add(recreatedByUpdater ? hostFolder.TrimEnd('/', '\\') + (hostFolder.Contains('\\', StringComparison.Ordinal) ? "\\" : "/") + relative : labelFile);
        }

        var target = new ComposeTarget(project, options.ProjectDir, files, []);
        return new ComposeContext(project, options.AppService, app.Id, app, repository, tag!, channel, self, hostFolder, hostFiles, target);
    }

    // ── Host paths ───────────────────────────────────────────

    [GeneratedRegex(@"\A(?:/run/desktop/mnt/host|/host_mnt|/mnt/host)/([a-z])(/.*)?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DesktopHostPath();

    [GeneratedRegex(@"\A([a-z]):(/.*)?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DrivePath();

    // A host path in one comparable form. Linux paths stay as they are (case matters). Windows paths of
    // Docker Desktop ("D:\Stacks\klarix", "/run/desktop/mnt/host/d/Stacks/klarix", "/host_mnt/d/Stacks/klarix") become
    // "d:/stacks/klarix" (Windows file names do not depend on case).
    public static string NormalizeHostPath(string path)
    {
        var p = path.Replace('\\', '/');
        while (p.Length > 1 && p.EndsWith('/')) p = p[..^1];
        if (DesktopHostPath().Match(p) is { Success: true } d) return (d.Groups[1].Value + ":" + d.Groups[2].Value).ToLowerInvariant();
        if (DrivePath().Match(p) is { Success: true } w) return (w.Groups[1].Value + ":" + w.Groups[2].Value).ToLowerInvariant();
        return p;
    }

    public static bool SameHostPath(string a, string b) => NormalizeHostPath(a) == NormalizeHostPath(b);

    // The part of `file` below `folder` with forward slashes, or null when it is not below it (or tries
    // to walk out with "..").
    public static string? RelativeTo(string folder, string file)
    {
        var f = NormalizeHostPath(folder);
        var p = NormalizeHostPath(file);
        if (!p.StartsWith(f + "/", StringComparison.Ordinal)) return null;
        var relative = file.Replace('\\', '/')[(file.Replace('\\', '/').Length - (p.Length - f.Length - 1))..];
        if (relative.Length == 0 || relative.Split('/').Any(part => part is "" or "." or "..")) return null;
        return relative;
    }
}
