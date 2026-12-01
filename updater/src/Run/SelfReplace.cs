using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Docker;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Run;

// The helper side of the self-update (command "self-replace", run in a one-shot container of the NEW
// updater image): waits until the old updater holds no lock, checks that Compose would recreate the
// updater with the same mounts, then recreates only the updater service.
public sealed record SelfReplaceArgs(string Project, string Service, string ProjectDirectory, IReadOnlyList<string> Files, string LockPath);

public sealed class SelfReplace(IDocker docker, IFileSystem fs, IClock clock, TextWriter output)
{
    public static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(30);

    // Strict: every value is checked for its shape; unknown options are refused.
    public static SelfReplaceArgs? Parse(IReadOnlyList<string> args)
    {
        string? project = null, service = null, dir = null, lockPath = null;
        var files = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            if (i + 1 >= args.Count) return null;
            var value = args[++i];
            switch (args[i - 1])
            {
                case "--project": project = value; break;
                case "--service": service = value; break;
                case "--project-dir": dir = value; break;
                case "--file": files.Add(value); break;
                case "--lock": lockPath = value; break;
                default: return null;
            }
        }
        if (project is null || service is null || dir is null || lockPath is null || files.Count == 0) return null;
        if (!UpdaterOptions.ServiceNamePattern().IsMatch(project) || !UpdaterOptions.ServiceNamePattern().IsMatch(service)) return null;
        bool Absolute(string p) => p.StartsWith('/') && !p.Split('/').Any(x => x is "." or "..") && !p.Contains(',', StringComparison.Ordinal);
        if (!Absolute(dir) || !Absolute(lockPath)) return null;
        if (files.Any(f => !Absolute(f) || !f.StartsWith(dir.TrimEnd('/') + "/", StringComparison.Ordinal))) return null;
        return new SelfReplaceArgs(project, service, dir, files, lockPath);
    }

    public async Task<int> RunAsync(SelfReplaceArgs a, CancellationToken ct = default)
    {
        var deadline = clock.UtcNow + MaxWait;
        while (fs.FileExists(a.LockPath))
        {
            if (clock.UtcNow >= deadline)
            {
                Say("Der alte Updater gibt seine Sperre nicht frei; die Selbstaktualisierung wird abgebrochen.");
                return 1;
            }
            await clock.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
        }

        var target = new ComposeTarget(a.Project, a.ProjectDirectory, a.Files, [a.Service]);
        try
        {
            var ids = await docker.FindContainersAsync(a.Project, a.Service, ct).ConfigureAwait(false);
            if (ids.Count == 1 && await docker.InspectContainerAsync(ids[0], ct).ConfigureAwait(false) is { } current)
            {
                var planned = await docker.ComposeConfigAsync(target, a.Service, ct).ConfigureAwait(false);
                if (MountComparer.FirstDifference(planned, current.Mounts) is { } differing)
                {
                    Say($"Der Updater würde mit einem anderen Einhängepunkt {differing} neu erstellt; die Selbstaktualisierung wird abgebrochen.");
                    return 1;
                }
            }
            await docker.ComposeUpAsync(target, a.Service, ct).ConfigureAwait(false);
            Say("Der Updater wurde durch die neue Version ersetzt.");
            return 0;
        }
        catch (DockerException ex)
        {
            Say($"Selbstaktualisierung fehlgeschlagen ({ex.Reason}): {Text.Line(ex.Detail ?? "")}");
            return 1;
        }
    }

    private void Say(string line) => output.WriteLine(RunLog.Prefix + line);
}
