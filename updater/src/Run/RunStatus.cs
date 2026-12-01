using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klarix.Api.Versioning;
using Klarix.Updater.Infrastructure;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Run;

// The run's state as the app sees it in /update/status.json, kept as a mutable
// builder and written as a whole after every change. The step list holds all nine forward steps from
// the start (pending until reached); a rollback appends its three steps.
public sealed class RunStatus
{
    private sealed class Step(string id)
    {
        public string Id { get; } = id;
        public string State { get; set; } = "pending";
        public DateTime? StartedAt { get; set; }
        public DateTime? EndedAt { get; set; }
    }

    private readonly List<Step> _steps = StepIds.Forward.Select(s => new Step(s.Id)).ToList();

    public RunStatus(string runId, string fromVersion, string targetVersion, DateTime startedAt)
    {
        RunId = runId;
        FromVersion = fromVersion;
        TargetVersion = targetVersion;
        StartedAt = startedAt;
    }

    public string RunId { get; }
    public string FromVersion { get; }
    public string TargetVersion { get; }
    public DateTime StartedAt { get; }
    public string State { get; private set; } = RunStates.Running;
    public string? CurrentStep { get; private set; }
    public bool AppOffline { get; set; }
    public bool? MigrationsRan { get; set; }
    public bool? DatabaseRestored { get; set; }
    public string? TargetDigest { get; set; }
    public string? ImageId { get; set; }
    public string? BackupFile { get; set; }
    public UpdateRunError? Error { get; private set; }
    public DateTime? FinishedAt { get; private set; }
    public bool IsFinished => FinishedAt is not null;

    public IReadOnlyList<(string Id, string State)> Steps => _steps.Select(s => (s.Id, s.State)).ToList();

    public void Begin(string stepId, DateTime now)
    {
        var step = _steps.FirstOrDefault(s => s.Id == stepId);
        if (step is null) { step = new Step(stepId); _steps.Add(step); }
        step.State = "running";
        step.StartedAt = now;
        step.EndedAt = null;
        CurrentStep = stepId;
    }

    public void Done(string stepId, DateTime now) => End(stepId, "done", now);
    public void Fail(string stepId, DateTime now) => End(stepId, "failed", now);

    private void End(string stepId, string state, DateTime now)
    {
        var step = _steps.FirstOrDefault(s => s.Id == stepId);
        if (step is null) return;
        step.State = state;
        step.EndedAt = now;
    }

    // Forward steps that were never reached when the run left the forward path.
    public void SkipPendingForward()
    {
        foreach (var s in _steps.Where(s => s.State == "pending" && StepIds.Forward.Any(f => f.Id == s.Id))) s.State = "skipped";
    }

    public void Finish(string state, UpdateRunError? error, DateTime now)
    {
        // A step still marked running when the run ends did not complete.
        foreach (var s in _steps.Where(s => s.State == "running")) { s.State = state == RunStates.Succeeded ? "done" : "failed"; s.EndedAt = now; }
        SkipPendingForward();
        State = state;
        Error = error;
        FinishedAt = now;
    }

    // Progress: the weights of the forward steps that are done (100 when the run succeeded).
    public int Progress =>
        State == RunStates.Succeeded ? 100 : StepIds.Forward.Where(f => _steps.Any(s => s.Id == f.Id && s.State == "done")).Sum(f => f.Weight);

    public UpdateRunStatus Build(DateTime now)
    {
        var index = CurrentStep is null ? 0 : _steps.FindIndex(s => s.Id == CurrentStep) + 1;
        return new UpdateRunStatus(
            UpdateProtocol.Version, RunId, State, CurrentStep, index, _steps.Count, Progress,
            _steps.Select(s => new UpdateStepStatus(s.Id, s.State, s.StartedAt, s.EndedAt)).ToList(),
            FromVersion, TargetVersion, TargetDigest, ImageId, AppOffline, MigrationsRan, DatabaseRestored, BackupFile,
            StartedAt, now, FinishedAt, Error);
    }

    // Rebuilds the builder from a status file of an earlier process (recovery after a restart).
    public static RunStatus From(UpdateRunStatus s)
    {
        var status = new RunStatus(s.RunId!, s.FromVersion!, s.TargetVersion!, s.StartedAt ?? s.UpdatedAt)
        {
            AppOffline = s.AppOffline,
            MigrationsRan = s.MigrationsRan,
            DatabaseRestored = s.DatabaseRestored,
            TargetDigest = s.TargetDigest,
            ImageId = s.ImageId,
            BackupFile = s.BackupFile,
        };
        status._steps.Clear();
        status._steps.AddRange(s.Steps.Select(x => new Step(x.Id) { State = x.State, StartedAt = x.StartedAt, EndedAt = x.EndedAt }));
        foreach (var f in StepIds.Forward.Where(f => status._steps.All(x => x.Id != f.Id))) status._steps.Add(new Step(f.Id));
        status.CurrentStep = s.Step;
        return status;
    }
}

// Writes the status to /update/status.json (for the app) and /state/runs/<id>/status.json (the
// updater's own record for retention and recovery). The protocol's serializer validates first; a status
// it refuses is a bug of the updater, logged and skipped, never a crash in the middle of a run.
public sealed class StatusWriter(IFileSystem fs, IClock clock, UpdaterOptions options, RunLog log)
{
    public void Write(RunStatus status)
    {
        byte[] bytes;
        try { bytes = Serialize(status.Build(clock.UtcNow)); }
        catch (ArgumentException ex)
        {
            log.Error("Interner Fehler: Statusdatei ungültig, nicht geschrieben (" + ex.Message + ").");
            return;
        }
        try
        {
            fs.WriteAtomic(Path.Combine(options.RunsDir, status.RunId, StatusFileName), bytes);
            fs.WriteAtomic(options.StatusPath, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Error("Statusdatei nicht schreibbar: " + ex.Message);
        }
    }

    public UpdateRunStatus? ReadRunStatus(string runId)
    {
        var path = Path.Combine(options.RunsDir, runId, StatusFileName);
        try
        {
            if (!fs.FileExists(path)) return null;
            var parsed = ParseStatus(fs.ReadAllBytes(path, MaxStatusBytes));
            return parsed.IsValid ? parsed.Value : null;
        }
        catch (IOException) { return null; }
    }
}
