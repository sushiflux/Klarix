using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;

namespace Klarix.Updater.Run;

// What is kept:
//   - run records: the last 20 runs in /state/runs and their log copies in /update/runs, counted apart for refused
//     requests (the last 20 of those as well), plus always the runs whose dumps are kept;
//   - backups in /backups: those of the last 3 successful runs; a backup of a failed run stays until the next
//     success. Only files of the updater's own naming scheme are ever deleted (klarix-...db, and klarix-...dump of
//     the PostgreSQL time); anything else in /backups (the operator's own files) is never touched.
public sealed class Retention(UpdaterServices s)
{
    private sealed record RunRecord(string Id, DateTime StartedAt, string? State, string? BackupFile);

    private List<RunRecord> Records()
    {
        var records = new List<RunRecord>();
        foreach (var dir in s.Fs.ListDirectories(s.Options.RunsDir))
        {
            var id = Path.GetFileName(dir);
            if (!UpdateProtocol.IsRequestId(id)) continue;
            var status = s.Status.ReadRunStatus(id);
            var rollback = RollbackStore.Read(s.Fs, s.Options, id, out _);
            records.Add(new RunRecord(id, status?.StartedAt ?? s.Fs.LastWriteUtc(dir), status?.State, status?.BackupFile ?? rollback?.BackupFile));
        }
        return records.OrderByDescending(r => r.StartedAt).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
    }

    // Refused requests changed nothing and anyone who can write to /update can produce them (one every two seconds),
    // so they are counted apart: the newest KeepRuns of them, and the newest KeepRuns of all other runs. A flood of
    // refusals can never push out the record of a run that changed the installation, which is what PruneDumps keeps
    // the backups by. The records of the runs whose dumps PruneDumps keeps are kept in any case.
    public void PruneRuns(string? currentRunId)
    {
        var records = Records();
        var refused = records.Where(r => r.State == UpdateProtocol.RunStates.Refused).ToList();
        var changing = records.Where(r => r.State != UpdateProtocol.RunStates.Refused).ToList();
        var keep = changing.Take(s.Options.KeepRuns)
            .Concat(refused.Take(s.Options.KeepRuns))
            .Concat(DumpOwners(records, currentRunId))
            .Select(r => r.Id)
            .ToHashSet(StringComparer.Ordinal);
        if (currentRunId is not null) keep.Add(currentRunId);

        foreach (var r in records.Where(r => !keep.Contains(r.Id)))
        {
            s.Fs.DeleteDirectory(Path.Combine(s.Options.RunsDir, r.Id));
            s.Log.Info($"Alter Lauf {r.Id} aus der Ablage entfernt.");
        }
        // Never through a link at /update/runs: its target is not the updater's folder (see RunLog.EnsurePublicRunsDirectory).
        if (!s.Log.PublicRunsDirectoryUsable()) return;
        foreach (var file in s.Fs.ListFiles(s.Options.PublicRunsDir))
        {
            var name = Path.GetFileName(file);
            if (!name.EndsWith(".log", StringComparison.Ordinal)) continue;
            var id = name[..^4];
            if (UpdateProtocol.IsRequestId(id) && !keep.Contains(id)) s.Fs.DeleteFile(file);
        }
    }

    // The runs whose dumps are kept: the newest KeepSuccessfulDumps successful runs with a dump (the current run counts
    // as one, its cleanup is part of its success). Records are newest first.
    private IEnumerable<RunRecord> DumpOwners(List<RunRecord> records, string? currentRunId) =>
        records.Where(r => r.State == UpdateProtocol.RunStates.Succeeded || r.Id == currentRunId)
            .Where(r => r.BackupFile is not null)
            .Take(s.Options.KeepSuccessfulDumps);

    public void PruneDumps(string? currentRunId)
    {
        var keep = DumpOwners(Records(), currentRunId)
            .Select(r => r.BackupFile!)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var file in s.Fs.ListFiles(s.Options.BackupDir))
        {
            var name = Path.GetFileName(file);
            var dump = name.EndsWith(".sha256", StringComparison.Ordinal) ? name[..^7]
                : name.EndsWith(".tmp", StringComparison.Ordinal) ? name[..^4]
                : name.EndsWith(BackupRepair.UnverifiedSuffix, StringComparison.Ordinal) ? name[..^BackupRepair.UnverifiedSuffix.Length]
                : name;
            // Both names the updater ever wrote: .db (protocol 2) and the .dump of protocol 1 left from before the move to SQLite.
            if (!BackupNames.IsKnown(dump) || keep.Contains(dump)) continue;
            s.Fs.DeleteFile(file);
            s.Log.Info($"Alte Sicherung {name} gelöscht.");
        }
    }
}
