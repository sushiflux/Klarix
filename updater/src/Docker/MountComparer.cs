using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Klarix.Updater.Docker;

// The path trap: Compose resolves a relative bind mount ("./data:/data") against ITS project
// directory. Inside the updater that is /project, so a recreate would mount /project/data of the host
// (an empty folder) and the app would start without its data. Before anything changes, the mounts
// Compose would create now (compose config, resolved inside the updater) are compared with the mounts of
// the running container; any difference refuses the update and names the mount's target.
public static partial class MountComparer
{
    // An anonymous volume (VOLUME in the image, not named in the compose file) has a 64-hex name.
    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnonymousVolumeName();

    // Returns the target path of the first mount that differs, or null when all match.
    public static string? FirstDifference(ComposeServiceConfig planned, IReadOnlyList<MountInfo> running)
    {
        var plannedByTarget = new Dictionary<string, ComposeMount>(StringComparer.Ordinal);
        foreach (var m in planned.Mounts.Where(m => m.Type is "bind" or "volume"))
            plannedByTarget[Clean(m.Target)] = m;
        var runningByTarget = new Dictionary<string, MountInfo>(StringComparer.Ordinal);
        foreach (var m in running.Where(m => m.Type is "bind" or "volume"))
            runningByTarget[Clean(m.Destination)] = m;

        foreach (var (target, plan) in plannedByTarget.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!runningByTarget.TryGetValue(target, out var now)) return target;
            if (plan.Type != now.Type) return target;
            if (plan.Type == "volume")
            {
                // An unnamed volume in the compose file ("- /data") is a fresh anonymous volume either way.
                if (plan.Source is null) continue;
                if (!string.Equals(plan.Source, now.Name, StringComparison.Ordinal)) return target;
            }
            else if (plan.Source is null || now.Source is null || !ComposeResolver.SameHostPath(plan.Source, now.Source))
            {
                return target;
            }
        }

        // A mount the running container has and the compose file no longer names would be lost, except
        // the anonymous volume of an image VOLUME that Compose carries over on recreate.
        foreach (var (target, now) in runningByTarget.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (plannedByTarget.ContainsKey(target)) continue;
            if (now.Type == "volume" && now.Name is not null && AnonymousVolumeName().IsMatch(now.Name)) continue;
            return target;
        }
        return null;
    }

    private static string Clean(string path) => path.Length > 1 ? path.TrimEnd('/') : path;
}
