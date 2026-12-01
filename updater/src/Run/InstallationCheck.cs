using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Docker;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Run;

// Recovery acts on the rollback record of a run that may be days old: the operator may have stopped the updater in
// the middle of an update and then updated by hand ("docker compose pull && docker compose up -d", also back to the
// old version). Acting on the old record then would stop the app the operator runs now, retag, and swap the database
// back, so everything written since ends in <db>_failed_*. This check tells whether the app containers are still the
// ones the run (or an earlier recovery of it) left behind; only then may Recovery act.
//
// What the updater itself can leave, at any phase of a run or its way back:
//   - the old container (OldContainerId, OldImageId), running or stopped;
//   - a container it created with "compose up" (start_app, or rollback_health of a way back), running the new or the
//     old image. Compose recreates only in those two steps, and every one of them is written as "running" to the
//     run's own record in /state BEFORE the Compose call. The Compose CLI runs under DockerCli.ComposeTimeout and is
//     killed with the updater, so such a container is created no later than that step's start plus the timeout,
//     and otherwise no later than the run's last record;
//   - a renamed leftover of an interrupted recreate (Compose renames the old container first): old image, old creation;
//   - no container at all (killed in the middle of a recreate).
// A host or Docker restart restarts containers, it never recreates them: the creation time stays.
//
// So the installation counts as changed when an app container
//   (a) runs an image that is neither the run's old nor its new image (a manual update to another version), or
//   (b) is not the old container and was created after the latest moment the updater could have created it
//       (a manual recreate, also with the old or the new image, e.g. a return to the old version by hand).
// The channel tag is deliberately not compared: the pre-flight does not require it to point at the running image, so
// a tag pulled by hand before the run would wrongly stop the recovery of a run that left the app stopped; and a tag
// alone changes nothing the way back could lose (it retags before it recreates).
public sealed class InstallationCheck(UpdaterServices s)
{
    // Covers the second-precision timestamps of the record and small clock corrections between the run and Docker.
    public static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    public sealed record Result(int AppContainers, string? Change, DateTime LastRecord);

    public async Task<Result> InspectAsync(RollbackState r, CancellationToken ct = default)
    {
        var record = s.Status.ReadRunStatus(r.RunId);
        var last = LastRecord(record, r);
        var latestOwnCreation = LatestOwnCreation(record, last) + Margin;

        var ids = await s.Docker.FindContainersAsync(r.Project, r.AppService, ct).ConfigureAwait(false);
        foreach (var id in ids)
        {
            var c = await s.Docker.InspectContainerAsync(id, ct).ConfigureAwait(false);
            if (c is null) continue;    // removed between the two calls
            var name = c.Name.Length > 0 ? c.Name : ShortId(c.Id);
            if (c.ImageId != r.OldImageId && c.ImageId != r.NewImageId)
                return new Result(ids.Count,
                    $"Der App-Container {name} läuft mit dem Image {c.ImageId}. Dieser Lauf kennt nur {r.OldImageId} ({r.FromVersion}) " +
                    $"und {r.NewImageId ?? "-"} ({r.TargetVersion}); Klarix wurde seitdem von Hand auf ein anderes Image umgestellt.", last);
            var isOld = c.Id.StartsWith(r.OldContainerId, StringComparison.Ordinal);
            if (!isOld && c.Created is { } created && created > latestOwnCreation)
                return new Result(ids.Count,
                    $"Der App-Container {name} wurde am {Format(created)} erstellt, nach dem letzten Schritt dieses Laufs ({Format(last)}); " +
                    "der Updater hat ihn nicht erstellt, Klarix wurde seitdem von Hand neu erstellt.", last);
        }
        return new Result(ids.Count, null, last);
    }

    // The latest moment the run's own records prove the updater was at work: the status written last (every write
    // carries its time) and the rollback record (rewritten at each phase change).
    internal DateTime LastRecord(UpdateRunStatus? record, RollbackState r)
    {
        var times = new List<DateTime> { r.StartedAt };
        if (record is not null)
        {
            times.Add(record.UpdatedAt);
            if (record.FinishedAt is { } f) times.Add(f);
            foreach (var step in record.Steps)
            {
                if (step.StartedAt is { } a) times.Add(a);
                if (step.EndedAt is { } b) times.Add(b);
            }
        }
        try { times.Add(s.Fs.LastWriteUtc(RollbackStore.PathOf(s.Options, r.RunId))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return times.Max();
    }

    // A Compose call may still have been running when the updater stopped: its step is "running" in the record.
    // Without a record nothing says it was not, so the timeout is allowed after the last record.
    internal static DateTime LatestOwnCreation(UpdateRunStatus? record, DateTime last)
    {
        if (record is null) return last + DockerCli.ComposeTimeout;
        var latest = last;
        foreach (var step in record.Steps)
            if (step is { Id: StepIds.StartApp or StepIds.RollbackHealth, State: "running", StartedAt: { } started }
                && started + DockerCli.ComposeTimeout > latest)
                latest = started + DockerCli.ComposeTimeout;
        return latest;
    }

    private static string ShortId(string id) => id.Length > 12 ? id[..12] : id;

    internal static string Format(DateTime utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);
}
