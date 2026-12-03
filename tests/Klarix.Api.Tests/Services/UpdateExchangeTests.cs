using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Services;

// Shared by the update tests: valid files of the protocol with invented versions and ids.
internal static class UpdateTestData
{
    public const string Running = "v2026.11.12.13.557";
    public const string Target = "v2099.1.5.1.1";
    public static readonly string RunId = "3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11";
    public static readonly DateTime Start = new(2030, 3, 4, 10, 0, 0, DateTimeKind.Utc);

    public static UpdaterHeartbeat Heartbeat(DateTime at, bool ready = true, string? notReadyCode = null) =>
        new(UpdateProtocol.Version, UpdateProtocol.Version, "v2099.1.5.1.1", at, true, "klarix", "klarix", "nightly", ready, ready ? null : notReadyCode);

    public static UpdateRequest Request(DateTime at, string? id = null, int userId = 7, string userName = "pt-admin") =>
        new(UpdateProtocol.Version, id ?? RunId, UpdateProtocol.UpdateAction, Running, Target, "nightly", at, new UpdateRequester(userId, userName));

    // A status that passes the strict validation for every state (an end time and an error where the state needs them).
    public static UpdateRunStatus Status(
        string state, DateTime at, string? runId = null, string? errorCode = "updater.health_timeout",
        IReadOnlyList<string>? errorParams = null, bool? migrationsRan = null, string? backupFile = null, bool appOffline = false)
    {
        var terminal = state is not ("running" or "idle");
        var needsError = state is "refused" or "failed" or "rolled_back" or "rollback_failed" or "interrupted";
        return new UpdateRunStatus(
            UpdateProtocol.Version, runId ?? RunId, state,
            terminal ? "cleanup" : "backup", terminal ? 9 : 5, 9, terminal ? 100 : 40,
            [new UpdateStepStatus("preflight", "done", at.AddSeconds(-60), at.AddSeconds(-55))],
            Running, Target, null, null, appOffline, migrationsRan, null, backupFile,
            at.AddSeconds(-102), at, terminal ? at : null,
            needsError ? new UpdateRunError(errorCode!, errorParams, "technical text", null) : null);
    }

    public static string Ts(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    public static void Write(string folder, string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(folder, name), bytes);
    public static void Write(string folder, UpdaterHeartbeat heartbeat) => Write(folder, UpdateProtocol.HeartbeatFileName, UpdateProtocol.Serialize(heartbeat));
    public static void Write(string folder, UpdateRunStatus status) => Write(folder, UpdateProtocol.StatusFileName, UpdateProtocol.Serialize(status));

    public static UpdateExchange Exchange(string folder, TimeProvider time, CapturingLogger<UpdateExchange>? log = null,
        Func<string, FileStreamOptions, FileStream>? openFile = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [UpdateExchange.DirectoryVariable] = folder }).Build();
        var logger = log ?? new CapturingLogger<UpdateExchange>();
        return openFile is null ? new UpdateExchange(config, time, logger) : new UpdateExchange(config, time, logger) { OpenFile = openFile };
    }

    // What the operating system does when the folder or the file belongs to another user (EACCES): the open call fails
    // with UnauthorizedAccessException. `denied` can be flipped by the test while it runs.
    public static Func<string, FileStreamOptions, FileStream> Refusing(Func<bool> denied) => (path, options) =>
        denied() ? throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.") : new FileStream(path, options);

    // Symbolic links need a privilege on Windows; a machine without it cannot run these checks.
    public static bool TryLink(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return false; }
    }
}

// The folder shared with the updater: what the app trusts from it (heartbeat, status), what it writes into it (the
// request) and what it refuses (symlinks, oversize files, files of another layout).
public sealed class UpdateExchangeTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(UpdateTestData.Start));

    public void Dispose() => _dir.Dispose();

    private UpdateExchange Exchange(CapturingLogger<UpdateExchange>? log = null) => UpdateTestData.Exchange(_dir.Path, _time, log);

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // ---------- heartbeat ----------

    // ---------- refused access (a PUID/PGID that differs from the updater's) ----------

    [Fact]
    public void A_folder_the_system_closes_to_the_app_is_a_denied_updater_not_a_missing_one()
    {
        // The heartbeat file is not even visible (the updater handed the folder to another user: mode 700), so FileInfo.Exists is false.
        var log = new CapturingLogger<UpdateExchange>();
        var exchange = UpdateTestData.Exchange(_dir.Path, _time, log, UpdateTestData.Refusing(() => true));

        var state = exchange.ReadUpdater();

        Assert.True(state.AccessDenied);
        Assert.False(state.Present);
        Assert.False(state.Ready);
    }

    [Fact]
    public void A_heartbeat_file_the_system_refuses_to_open_is_denied_too()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Heartbeat(Now));
        var exchange = UpdateTestData.Exchange(_dir.Path, _time, null, UpdateTestData.Refusing(() => true));

        Assert.True(exchange.ReadUpdater().AccessDenied);
    }

    [Fact]
    public void A_really_missing_heartbeat_stays_absent_and_is_not_reported_as_denied()
    {
        var log = new CapturingLogger<UpdateExchange>();
        var exchange = UpdateTestData.Exchange(_dir.Path, _time, log, UpdateTestData.Refusing(() => false));

        var state = exchange.ReadUpdater();

        Assert.False(state.AccessDenied);
        Assert.False(state.Present);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void A_refusal_is_logged_once_per_state_change_and_names_the_cause()
    {
        var denied = true;
        var log = new CapturingLogger<UpdateExchange>();
        var exchange = UpdateTestData.Exchange(_dir.Path, _time, log, UpdateTestData.Refusing(() => denied));

        for (var i = 0; i < 5; i++) Assert.True(exchange.ReadUpdater().AccessDenied);   // the UI polls every few seconds
        var warning = Assert.Single(log.Entries);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, warning.Level);
        Assert.Contains("PUID", warning.Message);
        Assert.Contains("PGID", warning.Message);
        Assert.Contains(UpdateProtocol.HeartbeatFileName, warning.Message);

        // Access works again (same PUID, updater restarted): normal reading, and a later refusal is a new state and is logged again.
        denied = false;
        UpdateTestData.Write(_dir.Path, UpdateTestData.Heartbeat(Now));
        var ok = exchange.ReadUpdater();
        Assert.True(ok.Present);
        Assert.False(ok.AccessDenied);
        Assert.Single(log.Entries);

        denied = true;
        Assert.True(exchange.ReadUpdater().AccessDenied);
        Assert.Equal(2, log.Entries.Count);
    }

    [Fact]
    public void A_closed_folder_does_not_look_like_a_foreign_request_that_blocks()
    {
        var exchange = UpdateTestData.Exchange(_dir.Path, _time, null, UpdateTestData.Refusing(() => true));

        Assert.Null(exchange.ReadPendingRequest());
        Assert.Null(exchange.ReadStatus());
    }

    [Fact]
    public void A_folder_in_the_place_of_the_heartbeat_is_not_an_access_problem()
    {
        Directory.CreateDirectory(Path.Combine(_dir.Path, UpdateProtocol.HeartbeatFileName));
        var exchange = UpdateTestData.Exchange(_dir.Path, _time, null, UpdateTestData.Refusing(() => true));

        Assert.False(exchange.ReadUpdater().AccessDenied);
    }

    [Fact]
    public void Without_a_folder_or_a_file_there_is_no_updater()
    {
        Assert.False(UpdateTestData.Exchange(Path.Combine(_dir.Path, "missing"), _time).ReadUpdater().Present);
        Assert.False(Exchange().ReadUpdater().Present);
    }

    [Fact]
    public void A_fresh_heartbeat_makes_the_updater_present_and_carries_its_version_and_readiness()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Heartbeat(Now.AddSeconds(-20)));

        var state = Exchange().ReadUpdater();

        Assert.True(state.Present);
        Assert.True(state.ProtocolOk);
        Assert.True(state.Ready);
        Assert.Equal("v2099.1.5.1.1", state.Version);
        Assert.Null(state.NotReadyCode);
    }

    [Fact]
    public void A_heartbeat_that_says_not_ready_carries_its_code()
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Heartbeat(Now, ready: false, notReadyCode: "updater.docker_unreachable"));

        var state = Exchange().ReadUpdater();

        Assert.True(state.Present);
        Assert.False(state.Ready);
        Assert.Equal("updater.docker_unreachable", state.NotReadyCode);
    }

    [Theory]
    [InlineData(89, true)]
    [InlineData(91, false)]
    public void A_heartbeat_counts_for_90_seconds(int ageSeconds, bool present)
    {
        UpdateTestData.Write(_dir.Path, UpdateTestData.Heartbeat(Now.AddSeconds(-ageSeconds)));
        Assert.Equal(present, Exchange().ReadUpdater().Present);
    }

    [Fact]
    public void A_heartbeat_of_another_protocol_is_present_but_not_ok_so_the_app_can_say_update_the_updater()
    {
        var json = $$"""{ "schema": 1, "protocol": 1, "version": "v2099.2.1.0.4", "heartbeatAt": "{{UpdateTestData.Ts(Now)}}", "somethingNew": true }""";
        UpdateTestData.Write(_dir.Path, UpdateProtocol.HeartbeatFileName, System.Text.Encoding.UTF8.GetBytes(json));

        var state = Exchange().ReadUpdater();

        Assert.True(state.Present);
        Assert.False(state.ProtocolOk);
        Assert.False(state.Ready);
        Assert.Equal("v2099.2.1.0.4", state.Version);
    }

    [Fact]
    public void A_stale_heartbeat_of_another_protocol_is_no_updater_at_all()
    {
        var json = $$"""{ "schema": 1, "protocol": 1, "version": "v2099.2.1.0.4", "heartbeatAt": "{{UpdateTestData.Ts(Now.AddMinutes(-10))}}" }""";
        UpdateTestData.Write(_dir.Path, UpdateProtocol.HeartbeatFileName, System.Text.Encoding.UTF8.GetBytes(json));

        Assert.False(Exchange().ReadUpdater().Present);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{ "schema": 2, "protocol": 2, "version": "v2099.1.5.1.1" }""")]
    public void A_malformed_heartbeat_is_no_updater_and_is_reported_once(string content)
    {
        UpdateTestData.Write(_dir.Path, UpdateProtocol.HeartbeatFileName, System.Text.Encoding.UTF8.GetBytes(content));
        var log = new CapturingLogger<UpdateExchange>();
        var exchange = Exchange(log);

        Assert.False(exchange.ReadUpdater().Present);
        Assert.False(exchange.ReadUpdater().Present);
        Assert.False(exchange.ReadUpdater().Present);

        Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public void An_oversize_heartbeat_is_turned_away_without_being_read()
    {
        UpdateTestData.Write(_dir.Path, UpdateProtocol.HeartbeatFileName, new byte[UpdateProtocol.MaxHeartbeatBytes + 1]);
        Assert.False(Exchange().ReadUpdater().Present);
    }

    [Fact]
    public void A_symlinked_heartbeat_is_never_followed()
    {
        var real = Path.Combine(_dir.Path, "real.json");
        UpdateTestData.Write(_dir.Path, "real.json", UpdateProtocol.Serialize(UpdateTestData.Heartbeat(Now)));
        if (!UpdateTestData.TryLink(Path.Combine(_dir.Path, UpdateProtocol.HeartbeatFileName), real))
        {
            Assert.Skip("This machine cannot create symbolic links.");
            return;
        }
        Assert.False(Exchange().ReadUpdater().Present);
    }

    // ---------- status ----------

    [Fact]
    public void A_valid_status_is_read_and_a_missing_one_is_null()
    {
        var exchange = Exchange();
        Assert.Null(exchange.ReadStatus());

        UpdateTestData.Write(_dir.Path, UpdateTestData.Status("running", Now));

        var status = exchange.ReadStatus();
        Assert.Equal("running", status!.State);
        Assert.Equal(UpdateTestData.RunId, status.RunId);
    }

    [Fact]
    public void A_status_with_an_unknown_member_a_wrong_state_or_too_large_is_ignored()
    {
        var exchange = Exchange();
        var good = System.Text.Encoding.UTF8.GetString(UpdateProtocol.Serialize(UpdateTestData.Status("running", Now)));

        UpdateTestData.Write(_dir.Path, UpdateProtocol.StatusFileName, System.Text.Encoding.UTF8.GetBytes(good.Replace("\"schema\":2", "\"schema\":2,\"extra\":1")));
        Assert.Null(exchange.ReadStatus());

        UpdateTestData.Write(_dir.Path, UpdateProtocol.StatusFileName, System.Text.Encoding.UTF8.GetBytes(good.Replace("\"running\"", "\"exploded\"")));
        Assert.Null(exchange.ReadStatus());

        UpdateTestData.Write(_dir.Path, UpdateProtocol.StatusFileName, new byte[UpdateProtocol.MaxStatusBytes + 1]);
        Assert.Null(exchange.ReadStatus());
    }

    [Fact]
    public void A_symlinked_status_is_never_followed()
    {
        UpdateTestData.Write(_dir.Path, "real.json", UpdateProtocol.Serialize(UpdateTestData.Status("running", Now)));
        if (!UpdateTestData.TryLink(Path.Combine(_dir.Path, UpdateProtocol.StatusFileName), Path.Combine(_dir.Path, "real.json")))
        {
            Assert.Skip("This machine cannot create symbolic links.");
            return;
        }
        Assert.Null(Exchange().ReadStatus());
    }

    // ---------- request ----------

    [Fact]
    public void The_request_is_written_as_the_protocol_says_without_leftovers()
    {
        var exchange = Exchange();
        var request = UpdateTestData.Request(Now);

        exchange.WriteRequest(request);

        var bytes = File.ReadAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName));
        Assert.Equal(UpdateProtocol.Serialize(request), bytes);
        Assert.True(UpdateProtocol.ParseRequest(bytes).IsValid);
        Assert.Equal([UpdateProtocol.RequestFileName], Directory.GetFiles(_dir.Path).Select(Path.GetFileName).ToArray());   // no temp file stays
        Assert.Equal(request.Id, exchange.ReadPendingRequest()!.Request!.Id);
    }

    [Fact]
    public void The_request_file_is_readable_by_its_owner_only_on_Unix()
    {
        if (OperatingSystem.IsWindows()) { Assert.Skip("Unix file modes only."); return; }
        Exchange().WriteRequest(UpdateTestData.Request(Now));

        var mode = File.GetUnixFileMode(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
    }

    [Fact]
    public void A_second_request_never_replaces_the_first()
    {
        var exchange = Exchange();
        var first = UpdateTestData.Request(Now);
        exchange.WriteRequest(first);

        Assert.Throws<UpdateExchange.RequestExistsException>(() =>
            exchange.WriteRequest(UpdateTestData.Request(Now, id: "11111111-2222-4333-8444-555555555555")));

        Assert.Equal(UpdateProtocol.Serialize(first), File.ReadAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName)));
        Assert.Single(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public void A_symlink_under_the_name_of_the_request_counts_as_there_and_is_not_written_through()
    {
        var victim = Path.Combine(_dir.Path, "victim.txt");
        File.WriteAllText(victim, "keep");
        if (!UpdateTestData.TryLink(Path.Combine(_dir.Path, UpdateProtocol.RequestFileName), victim))
        {
            Assert.Skip("This machine cannot create symbolic links.");
            return;
        }

        Assert.Throws<UpdateExchange.RequestExistsException>(() => Exchange().WriteRequest(UpdateTestData.Request(Now)));
        Assert.Equal("keep", File.ReadAllText(victim));
        Assert.NotNull(Exchange().ReadPendingRequest());   // it blocks, as an unreadable foreign file
        Assert.Null(Exchange().ReadPendingRequest()!.Request);
    }

    [Fact]
    public void A_request_the_app_would_not_have_written_is_refused_before_anything_is_written()
    {
        var invalid = UpdateTestData.Request(Now) with { TargetVersion = "v2099.1.5.1.1; rm -rf /" };

        Assert.Throws<ArgumentException>(() => Exchange().WriteRequest(invalid));
        Assert.Empty(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public void A_foreign_file_under_the_request_name_is_pending_but_not_a_request_and_can_be_withdrawn()
    {
        UpdateTestData.Write(_dir.Path, UpdateProtocol.RequestFileName, System.Text.Encoding.UTF8.GetBytes("{\"schema\":1,\"id\":\"x\"}"));
        var exchange = Exchange();

        var pending = exchange.ReadPendingRequest();
        Assert.NotNull(pending);
        Assert.Null(pending.Request);

        Assert.True(exchange.TryRemoveRequest());
        Assert.Null(exchange.ReadPendingRequest());
    }

    // ---------- run log ----------

    private void WriteLog(string runId, byte[] bytes)
    {
        Directory.CreateDirectory(Path.Combine(_dir.Path, UpdateProtocol.RunsDirectoryName));
        File.WriteAllBytes(Path.Combine(_dir.Path, UpdateProtocol.RunsDirectoryName, runId + ".log"), bytes);
    }

    [Fact]
    public void The_log_of_a_run_is_read_as_text()
    {
        WriteLog(UpdateTestData.RunId, System.Text.Encoding.UTF8.GetBytes("Schritt 1: preflight\nSchritt 2: pull\n"));
        Assert.Equal("Schritt 1: preflight\nSchritt 2: pull\n", Exchange().ReadRunLog(UpdateTestData.RunId));
    }

    [Fact]
    public void A_long_log_is_cut_to_its_last_256_KB_at_a_line_start()
    {
        var line = new string('x', 99) + "\n";
        var bytes = System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(line, 4000)));   // 400 000 bytes
        WriteLog(UpdateTestData.RunId, bytes);

        var text = Exchange().ReadRunLog(UpdateTestData.RunId)!;

        Assert.True(text.Length <= UpdateExchange.MaxLogBytes);
        Assert.StartsWith(new string('x', 99) + "\n", text);
        Assert.EndsWith("\n", text);
    }

    [Theory]
    [InlineData("../status")]
    [InlineData("..\\..\\x")]
    [InlineData("3F0C9A52-6C0E-4A4E-9D55-7A1D2B9C0E11")]   // not lower case
    [InlineData("not-an-id")]
    [InlineData("")]
    public void The_run_id_is_checked_before_it_touches_a_path(string runId)
    {
        File.WriteAllText(Path.Combine(_dir.Path, "status.log"), "secret");
        Assert.Null(Exchange().ReadRunLog(runId));
    }

    [Fact]
    public void Control_characters_in_a_log_are_replaced()
    {
        WriteLog(UpdateTestData.RunId, System.Text.Encoding.UTF8.GetBytes("ok\u001b[31mred\u0007\n"));
        Assert.Equal("ok?[31mred?\n", Exchange().ReadRunLog(UpdateTestData.RunId));
    }

    [Fact]
    public void A_symlinked_log_is_never_followed_and_an_unknown_run_has_none()
    {
        Assert.Null(Exchange().ReadRunLog(UpdateTestData.RunId));

        File.WriteAllText(Path.Combine(_dir.Path, "outside.txt"), "private");
        Directory.CreateDirectory(Path.Combine(_dir.Path, UpdateProtocol.RunsDirectoryName));
        if (!UpdateTestData.TryLink(Path.Combine(_dir.Path, UpdateProtocol.RunsDirectoryName, UpdateTestData.RunId + ".log"), Path.Combine(_dir.Path, "outside.txt")))
        {
            Assert.Skip("This machine cannot create symbolic links.");
            return;
        }
        Assert.Null(Exchange().ReadRunLog(UpdateTestData.RunId));
    }
}
