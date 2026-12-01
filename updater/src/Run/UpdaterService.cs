using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Run;

// The "run" command: recovery first, then the heartbeat every 30 s and a look for a request every 2 s.
// One run at a time: while a run is active, a second request simply waits in /update and is checked
// afterwards (by then it is usually expired or names an old version and is refused).
public sealed class UpdaterService(UpdaterServices s)
{
    private readonly Heartbeat _heartbeat = new(s);
    private int _running;

    public Heartbeat Heartbeat => _heartbeat;

    public async Task RunAsync(CancellationToken ct)
    {
        var o = s.Options;
        s.Log.Info($"Klarix-Updater {o.OwnVersion} startet (Kanal {ReleaseOffers.ChannelNameOf(o.OwnChannel)}, Dienst {o.AppService}, " +
                   $"Release-Quelle {o.ApiBase}/repos/{o.Repository}, Image {o.ImageRepository}).");
        if (o.AllowHttpSource)
            s.Log.Warn("KLARIX_UPDATE_SOURCE_ALLOW_HTTP ist gesetzt: die Release-Liste darf über unverschlüsseltes http geladen werden. Nur für Testumgebungen.");
        if (o.ConfigurationError is not null)
            s.Log.Error("Ungültige oder fehlende Einstellungen: " + o.ConfigurationError + ". Der Updater meldet sich als nicht bereit.");

        s.Fs.CreateDirectory(o.RunsDir);
        s.Log.EnsurePublicRunsDirectory();

        try
        {
            await new Recovery(s).RunAsync(ct).ConfigureAwait(false);
            await new HelperReaper(s).RunAsync(ct).ConfigureAwait(false);
            await _heartbeat.RefreshAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stopped while starting: nothing is "not ready" here and no heartbeat is written, the
            // previous one (if any) simply ages out.
            s.Log.Info("Klarix-Updater wurde während des Starts gestoppt.");
            return;
        }
        _heartbeat.Write();

        using var heartbeatLoop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var beats = HeartbeatLoopAsync(heartbeatLoop.Token);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                // A file problem in /update must not end the service (a restart loop would also restart
                // the recovery); it is logged and the next look comes in two seconds.
                try { await PollOnceAsync(ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    s.Log.Error("Fehler beim Lesen des Austauschordners: " + ex.Message);
                }
                await s.Clock.Delay(o.RequestPollInterval, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            await heartbeatLoop.CancelAsync().ConfigureAwait(false);
            try { await beats.ConfigureAwait(false); } catch (OperationCanceledException) { }
            s.Log.Info("Klarix-Updater beendet.");
        }
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        var lastRefresh = s.Clock.UtcNow;
        while (!ct.IsCancellationRequested)
        {
            await s.Clock.Delay(HeartbeatInterval, ct).ConfigureAwait(false);
            // Readiness is not re-checked during a run (it would compete with the run for Docker).
            if (Volatile.Read(ref _running) == 0 && s.Clock.UtcNow - lastRefresh >= s.Options.ReadinessInterval)
            {
                await _heartbeat.RefreshAsync(ct).ConfigureAwait(false);
                // A failed self-update leaves the old updater running: its helper's reason reaches the log within minutes.
                await new HelperReaper(s).RunAsync(ct).ConfigureAwait(false);
                lastRefresh = s.Clock.UtcNow;
            }
            _heartbeat.Write();
        }
    }

    // One look into /update. Public for the tests.
    public async Task<RunStatus?> PollOnceAsync(CancellationToken ct = default)
    {
        var reader = new RequestReader(s.Fs, s.Clock, s.Options, s.Log);
        if (!reader.HasRequest()) return null;
        var bytes = reader.Claim();
        if (bytes is null) return null;

        var check = reader.Check(bytes);
        if (check.Refusal is { } refusal)
        {
            WriteRefusal(reader, check, refusal);
            return null;
        }

        var request = check.Request!;
        reader.Remember(request.Id);
        Interlocked.Exchange(ref _running, 1);
        try
        {
            return await new UpdateRun(s).ExecuteAsync(request, ct).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
            // Not when the updater is being stopped: the readiness check would only start docker calls that are
            // cancelled at once, and a fresh "ready" heartbeat would invite a click to an updater that is going away.
            if (!ct.IsCancellationRequested)
            {
                await _heartbeat.RefreshAsync(ct).ConfigureAwait(false);
                _heartbeat.Write();
            }
        }
    }

    // A refused request still gets a status file when its id is readable, so the app shows the reason
    // instead of waiting 60 s for "not responding". A replayed id never touches the record of the run it
    // copies; only the shared status file says "refused".
    private void WriteRefusal(RequestReader reader, RequestCheck check, StepFailure refusal)
    {
        var id = check.Peek.Id;
        s.Log.Warn($"Update-Anfrage abgelehnt: {refusal.Code} [{string.Join(", ", refusal.Params)}].");
        var from = check.Peek.FromVersion ?? check.Peek.TargetVersion;
        var target = check.Peek.TargetVersion ?? check.Peek.FromVersion;
        if (id is null || from is null || target is null)
        {
            s.Log.Warn("Die Anfrage hat keine lesbare Id oder Version; es wird kein Status geschrieben.");
            return;
        }

        var now = s.Clock.UtcNow;
        var status = new RunStatus(id, from, target, now);
        status.Begin(StepIds.Preflight, now);
        status.Fail(StepIds.Preflight, now);
        // An id that was used before is never given a record again, whatever the refusal: an INVALID request is refused
        // before the replay check (Check), and the app knows the id of every earlier run. Writing its record here would
        // overwrite that run's status in /state, which the recovery and the retention decide by.
        var replay = refusal.Code == Codes.RequestReplayed || reader.Seen(id);
        status.Finish(RunStates.Refused, refusal.ToRunError(replay ? null : RunLog.PublicLogName(id), s.Log.Scrub), now);
        if (replay)
        {
            try { s.Fs.WriteAtomic(s.Options.StatusPath, Serialize(status.Build(now))); }
            catch (Exception ex) when (ex is IOException or ArgumentException) { s.Log.Error("Statusdatei nicht schreibbar: " + ex.Message); }
            return;
        }

        s.Fs.CreateDirectory(Path.Combine(s.Options.RunsDir, id));
        reader.Remember(id);
        s.Log.BeginRun(id);
        s.Log.Warn($"Update-Anfrage {id} abgelehnt: {refusal.Code} [{string.Join(", ", refusal.Params)}]. Es wurde nichts verändert.");
        if (refusal.Detail is { Length: > 0 } d) s.Log.Block("Technische Einzelheiten:", d);
        s.Status.Write(status);
        s.Log.EndRun();
        new Retention(s).PruneRuns(id);
    }
}
