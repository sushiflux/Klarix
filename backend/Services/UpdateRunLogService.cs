using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Versioning;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

// The app's view of the update run: what the updater reports in
// status.json, the request that is still waiting, and the entries in the activity log after a run.
//
//  - The run as the UI sees it (GetRunAsync): a waiting request is "queued" (only the app reports that state), the
//    status file is the run, and a request nobody claimed within 60 seconds is withdrawn and reported as failed
//    with update.updater_not_responding.
//  - The activity log after the run (ReconcileAsync): every run that ended is written exactly once, by the version
//    that is running afterwards (also after a restart of the app: the run id of the last row is kept in
//    SystemSettings, which is part of the database and therefore survives the restore of a rollback).
public sealed class UpdateRunLogService(
    UpdateExchange exchange,
    IDbContextFactory<AppDbContext> dbFactory,
    IServiceScopeFactory scopes,
    ILogger<UpdateRunLogService> logger)
{
    // SystemSettings keys: the run id of the last row written, and who asked for the last request (the status file
    // does not say; the activity-log row of the request is inside the dump, so this survives a rollback as well).
    public const string LastLoggedRunKey = "update.lastLoggedRunId";
    public const string LastRequestKey = "update.lastRequest";

    // The request this process wrote last: between the updater taking the file away and its first status the run
    // exists nowhere else.
    private sealed record Remembered(UpdateRequest Request, DateTime At);
    private sealed record Abandoned(string? RunId, string? FromVersion, string? TargetVersion, UpdateRequester? By, DateTime At);
    private sealed record Requester(string RunId, int? UserId, string UserName);

    private readonly object _memory = new();
    private readonly SemaphoreSlim _logGate = new(1, 1);
    private Remembered? _claimGap;
    private Abandoned? _abandoned;
    private Requester? _requesterCache;
    private string? _loggedRunId;
    private bool _loggedLoaded;

    // The sum of the forward steps; a queued run has not shown more yet.
    private static readonly int ForwardStepCount = UpdateProtocol.StepIds.Forward.Count;

    public UpdaterState GetUpdater() => exchange.ReadUpdater();

    // ── Requests this app wrote ───────────────────────────────

    public void RememberRequest(UpdateRequest request)
    {
        lock (_memory)
        {
            _claimGap = new Remembered(request, exchange.Now);
            _abandoned = null;
        }
    }

    // Who asked, stored before the request file is written (see LastRequestKey).
    public async Task RememberRequesterAsync(UpdateRequest request)
    {
        var json = JsonSerializer.Serialize(new { runId = request.Id, userId = request.RequestedBy.UserId, userName = request.RequestedBy.UserName });
        await UpsertSettingAsync(LastRequestKey, json);
        lock (_memory) _requesterCache = new Requester(request.Id, request.RequestedBy.UserId, request.RequestedBy.UserName);
    }

    // ── The run as the UI sees it ─────────────────────────────

    // True while a run is active or a request is waiting for the updater (the gap between the updater taking the
    // request away and its first status counts as active for 60 seconds).
    public bool IsBusy()
    {
        if (exchange.ReadPendingRequest() is not null) return true;
        var status = exchange.ReadStatus();
        return status is { State: UpdateProtocol.RunStates.Running } || ClaimGapActive(status);
    }

    // IsBusy after the withdrawal of an unclaimed request that is older than 60 seconds.
    public async Task<bool> IsBusyAsync()
    {
        await ExpireUnclaimedAsync();
        return IsBusy();
    }

    private bool ClaimGapActive(UpdateRunStatus? status)
    {
        lock (_memory)
        {
            if (_claimGap is not { } gap) return false;
            if (status?.RunId == gap.Request.Id) { _claimGap = null; return false; }
            return exchange.Now - gap.At < UpdateProtocol.RequestClaimTimeout;
        }
    }

    public async Task<UpdateRunDto?> GetRunAsync(UiLanguage language = UiLanguages.Default)
    {
        await ExpireUnclaimedAsync();

        var pending = exchange.ReadPendingRequest();
        if (pending?.Request is { } request) return Queued(request);
        if (pending is not null) return null;   // somebody else's file: it blocks, but it is not a run of ours

        var status = exchange.ReadStatus();
        Remembered? gap;
        lock (_memory) gap = _claimGap;
        if (gap is not null && ClaimGapActive(status)) return Queued(gap.Request);

        Abandoned? abandoned;
        lock (_memory) abandoned = _abandoned;
        if (status is { State: not UpdateProtocol.RunStates.Idle })
        {
            if (abandoned is not null && abandoned.At > status.UpdatedAt) return AbandonedRun(abandoned, language);
            return await FromStatusAsync(status, language);
        }
        return abandoned is null ? null : AbandonedRun(abandoned, language);
    }

    // The first 10 hex characters (upper case) of the SHA-256 of "update-run:<runId>": the same for every request
    // of the run, in the answer and in the server log line "Fehler-ID ...".
    public static string ErrorIdOf(string runId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("update-run:" + runId)))[..10];

    private static UpdateRunDto Queued(UpdateRequest request) => new(
        request.Id, UpdateProtocol.RunStates.Queued, null, 0, ForwardStepCount, 0, [],
        request.FromVersion, request.TargetVersion, false, null, null, null,
        request.RequestedAt, request.RequestedAt, null,
        new UpdateRequesterDto(request.RequestedBy.UserId, request.RequestedBy.UserName), null);

    private static UpdateRunDto AbandonedRun(Abandoned a, UiLanguage language) => new(
        a.RunId ?? "", UpdateProtocol.RunStates.Failed, null, 0, ForwardStepCount, 0, [],
        a.FromVersion, a.TargetVersion, false, null, null, null,
        null, a.At, a.At,
        a.By is null ? null : new UpdateRequesterDto(a.By.UserId, a.By.UserName),
        new UpdateErrorDto(ErrorCodes.UpdateUpdaterNotResponding, Messages.Update.UpdaterNotResponding.In(language),
            ErrorIdOf(a.RunId ?? "unknown"), null));

    private async Task<UpdateRunDto> FromStatusAsync(UpdateRunStatus s, UiLanguage language)
    {
        var requester = s.RunId is null ? null : await ResolveRequesterAsync(s.RunId);
        UpdateErrorDto? error = null;
        if (s.Error is { } e)
            error = new UpdateErrorDto(e.Code, Messages.Update.ForUpdaterError(e.Code, e.Params).In(language),
                ErrorIdOf(s.RunId ?? "unknown"), e.Detail);

        return new UpdateRunDto(
            s.RunId ?? "", s.State, s.Step, s.StepIndex, s.StepCount, s.Progress,
            s.Steps.Select(x => new UpdateStepDto(x.Id, x.State, x.StartedAt, x.EndedAt)).ToList(),
            s.FromVersion, s.TargetVersion, s.AppOffline, s.MigrationsRan, s.DatabaseRestored, s.BackupFile,
            s.StartedAt, s.UpdatedAt, s.FinishedAt,
            requester is { UserId: { } id } ? new UpdateRequesterDto(id, requester.UserName) : null,
            error);
    }

    // ── A request nobody claimed ──────────────────────────────

    // A request.json that is older than 60 seconds is taken back by the app: the updater is not there or not
    // listening. The run is "failed" (nothing was changed) and a new attempt is possible at once.
    //
    // The same holds for a request the updater did take but never answered: it removed request.json, yet within
    // 60 seconds no status with the run id of the request appeared (the updater could not read the id or the
    // versions of the file, so it had nothing it could write a status for). Without this the UI would show
    // "queued" for a minute and then fall back to the status of the previous run.
    public async Task ExpireUnclaimedAsync()
    {
        await ExpireUnclaimedRequestAsync();
        await ExpireUnansweredClaimAsync();
    }

    private async Task ExpireUnclaimedRequestAsync()
    {
        var first = exchange.ReadPendingRequest();
        if (first is null || exchange.Now - first.Written < UpdateProtocol.RequestClaimTimeout) return;

        await exchange.Gate.WaitAsync();
        try
        {
            var pending = exchange.ReadPendingRequest();   // the updater may have taken it a moment ago
            if (pending is null || exchange.Now - pending.Written < UpdateProtocol.RequestClaimTimeout) return;
            if (!exchange.TryRemoveRequest()) return;

            var request = pending.Request;
            lock (_memory)
            {
                _abandoned = new Abandoned(request?.Id, request?.FromVersion, request?.TargetVersion, request?.RequestedBy, exchange.Now);
                _claimGap = null;
            }
            logger.LogWarning("Fehler-ID {ErrorId}: Der Updater hat die Update-Anfrage {RunId} nicht innerhalb von {Seconds} Sekunden übernommen; sie wurde zurückgenommen.",
                ErrorIdOf(request?.Id ?? "unknown"), request?.Id ?? "(unlesbar)", (int)UpdateProtocol.RequestClaimTimeout.TotalSeconds);
            if (request is not null)
                await LogOnceAsync(request.Id, LogActions.UpdateFailed, LogCategories.Error,
                    $"{ErrorCodes.UpdateUpdaterNotResponding}, nichts verändert", request.RequestedBy.UserId, request.RequestedBy.UserName);
        }
        finally
        {
            exchange.Gate.Release();
        }
    }

    private async Task ExpireUnansweredClaimAsync()
    {
        if (!ClaimGapOverdue()) return;

        await exchange.Gate.WaitAsync();
        try
        {
            // Re-checked inside the gate: a new request may have replaced the gap, the updater may have answered.
            Remembered? gap;
            lock (_memory) gap = _claimGap;
            if (gap is null || exchange.ReadPendingRequest() is not null) return;
            if (exchange.Now - gap.At < UpdateProtocol.RequestClaimTimeout) return;
            if (exchange.ReadStatus()?.RunId == gap.Request.Id)
            {
                lock (_memory) if (ReferenceEquals(_claimGap, gap)) _claimGap = null;
                return;
            }

            var request = gap.Request;
            lock (_memory)
            {
                if (!ReferenceEquals(_claimGap, gap)) return;
                _abandoned = new Abandoned(request.Id, request.FromVersion, request.TargetVersion, request.RequestedBy, exchange.Now);
                _claimGap = null;
            }
            logger.LogWarning("Fehler-ID {ErrorId}: Der Updater hat die Update-Anfrage {RunId} übernommen, aber innerhalb von {Seconds} Sekunden keinen Status dazu geschrieben.",
                ErrorIdOf(request.Id), request.Id, (int)UpdateProtocol.RequestClaimTimeout.TotalSeconds);
            await LogOnceAsync(request.Id, LogActions.UpdateFailed, LogCategories.Error,
                $"{ErrorCodes.UpdateUpdaterNotResponding}, nichts verändert", request.RequestedBy.UserId, request.RequestedBy.UserName);
        }
        finally
        {
            exchange.Gate.Release();
        }
    }

    // The cheap check before the gate: a request this process wrote is older than 60 seconds and no file waits.
    private bool ClaimGapOverdue()
    {
        Remembered? gap;
        lock (_memory) gap = _claimGap;
        return gap is not null && exchange.Now - gap.At >= UpdateProtocol.RequestClaimTimeout && exchange.ReadPendingRequest() is null;
    }

    // ── The activity log after a run ──────────────────────────

    // Called at every start of the app and every few seconds: withdraws an unclaimed request and writes the entry
    // of a run that ended (once per run id).
    public async Task ReconcileAsync()
    {
        await ExpireUnclaimedAsync();

        var status = exchange.ReadStatus();
        if (status?.RunId is not { } runId || status.State is UpdateProtocol.RunStates.Idle or UpdateProtocol.RunStates.Running) return;
        if (_loggedLoaded && _loggedRunId == runId) return;   // the common case at every poll: nothing new

        var requester = await ResolveRequesterAsync(runId);
        var (action, category, detail) = Describe(status);
        if (status.Error is { } e)
            logger.LogWarning("Fehler-ID {ErrorId}: Update-Lauf {RunId} endete mit {State} ({Code}).", ErrorIdOf(runId), runId, status.State, e.Code);
        else
            logger.LogInformation("Update-Lauf {RunId} endete mit {State}: {From} → {Target}.", runId, status.State, status.FromVersion, status.TargetVersion);
        await LogOnceAsync(runId, action, category, detail, requester.UserId, requester.UserName);
    }

    private const string RecoverySkippedCode = "updater.recovery_skipped";

    // The row of a run that ended; the detail texts are German like the whole activity log.
    internal static (string Action, string Category, string Detail) Describe(UpdateRunStatus s)
    {
        var from = s.FromVersion ?? "?";
        var target = s.TargetVersion ?? "?";
        var code = s.Error?.Code ?? "?";
        switch (s.State)
        {
            case UpdateProtocol.RunStates.Succeeded:
                var detail = $"{from} → {target}";
                if (s.StartedAt is { } started && s.FinishedAt is { } finished && finished >= started)
                {
                    var d = finished - started;
                    detail += $", Dauer {(int)d.TotalMinutes}:{d.Seconds:00}";
                }
                if (s.BackupFile is { } file) detail += $", Sicherung {file}";
                return (LogActions.UpdateSucceeded, LogCategories.Admin, detail);

            // The recovery left the run alone (the installation had been changed by hand): nothing was restored.
            case UpdateProtocol.RunStates.Interrupted when code == RecoverySkippedCode:
                return (LogActions.UpdateFailed, LogCategories.Error,
                    $"{target} nicht abgeschlossen ({code}), Wiederherstellung übersprungen, nichts zurückgesetzt, Reste siehe Protokoll des Updaters");

            case UpdateProtocol.RunStates.RolledBack or UpdateProtocol.RunStates.Interrupted:
                var migrations = s.MigrationsRan switch { true => "ja", false => "nein", null => "unbekannt" };
                return (LogActions.UpdateRolledBack, LogCategories.Error,
                    $"{target} fehlgeschlagen ({code}), {from} wiederhergestellt, Migrationen gelaufen: {migrations}");

            case UpdateProtocol.RunStates.RollbackFailed:
                return (LogActions.UpdateRollbackFailed, LogCategories.Error, $"{code}, siehe Protokoll des Updaters");

            default:   // refused, failed
                return (LogActions.UpdateFailed, LogCategories.Error, $"{code}, nichts verändert");
        }
    }

    private async Task<bool> LogOnceAsync(string runId, string action, string category, string detail, int? userId, string userName)
    {
        await _logGate.WaitAsync();
        try
        {
            if (!_loggedLoaded)
            {
                _loggedRunId = await ReadSettingAsync(LastLoggedRunKey);
                _loggedLoaded = true;
            }
            if (_loggedRunId == runId) return false;

            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ActivityLogService>()
                .LogAsync(userId, userName, action, category, detail: detail);
            // After the row: a crash in between writes the row twice at worst, never loses it.
            await UpsertSettingAsync(LastLoggedRunKey, runId);
            _loggedRunId = runId;
            return true;
        }
        finally
        {
            _logGate.Release();
        }
    }

    // ── Who asked ─────────────────────────────────────────────

    private async Task<Requester> ResolveRequesterAsync(string runId)
    {
        lock (_memory)
            if (_requesterCache is { } cached && cached.RunId == runId) return cached;

        Requester found = new(runId, null, "Updater");
        try
        {
            if (await ReadSettingAsync(LastRequestKey) is { } json)
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("runId", out var id) && id.GetString() == runId &&
                    root.TryGetProperty("userId", out var uid) && uid.TryGetInt32(out var userId) &&
                    root.TryGetProperty("userName", out var name) && name.GetString() is { Length: > 0 } userName)
                    found = new Requester(runId, userId, userName);
            }
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Der Eintrag {Key} in den Einstellungen ist nicht lesbar.", LastRequestKey);
        }
        lock (_memory) _requesterCache = found;
        return found;
    }

    // ── Settings table ────────────────────────────────────────

    private async Task<string?> ReadSettingAsync(string key)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.SystemSettings.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync();
    }

    private async Task UpsertSettingAsync(string key, string value)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var setting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key);
        if (setting is null) db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
        else setting.Value = value;
        await db.SaveChangesAsync();
    }
}

// Runs UpdateRunLogService.ReconcileAsync at every start of the app (the entry of a run that ended while the app was
// restarted) and then every 10 seconds (a request nobody claims, a run that ends while the app keeps running).
public sealed class UpdateRunLogBackgroundService(IServiceScopeFactory scopes, ILogger<UpdateRunLogBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<UpdateRunLogService>().ReconcileAsync();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Der Abgleich mit dem Update-Lauf ist fehlgeschlagen.");
                }
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }
}
