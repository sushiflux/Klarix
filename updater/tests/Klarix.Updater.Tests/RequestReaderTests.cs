using System.Text;
using Klarix.Api.Versioning;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// Claim, replay and expiry of /update/request.json, and what the service writes for a refused request.
public sealed class RequestReaderTests
{
    private static RequestReader Reader(Scenario s) => new(s.Fs, s.Clock, s.Options, s.Services().Log);

    [Fact]
    public void Claim_takes_the_file_out_of_the_shared_folder()
    {
        var s = new Scenario();
        var request = s.Request();
        s.WriteRequest(request);
        var bytes = Reader(s).Claim();
        Assert.NotNull(bytes);
        Assert.False(s.Fs.FileExists("/update/request.json"));
        Assert.DoesNotContain(s.Fs.AllFiles, f => f.StartsWith("/update/.claimed-", StringComparison.Ordinal));
        var check = Reader(s).Check(bytes!);
        Assert.Null(check.Refusal);
        Assert.Equal(request, check.Request);
    }

    [Fact]
    public void No_request_no_claim() => Assert.Null(Reader(new Scenario()).Claim());

    [Fact]
    public void Symlinked_request_is_dropped_unread()
    {
        var s = new Scenario();
        s.Fs.PutLink("/update/request.json");
        Assert.Null(Reader(s).Claim());
        Assert.False(s.Fs.FileExists("/update/request.json"));
    }

    [Fact]
    public void Oversized_request_is_invalid()
    {
        var s = new Scenario();
        s.Fs.Put("/update/request.json", new string(' ', MaxRequestBytes + 1));
        var bytes = Reader(s).Claim()!;
        Assert.Equal(Codes.RequestInvalid, Reader(s).Check(bytes).Refusal!.Code);
    }

    [Theory]
    [InlineData("{\"schema\":2,\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\",\"action\":\"update\",\"fromVersion\":\"v2026.12.1.0.1\",\"targetVersion\":\"v2026.12.12.0.88\",\"targetChannel\":\"nightly\",\"requestedAt\":\"2026-12-01T14:05:00Z\",\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"},\"image\":\"evil\"}", "unknown_member:image")]
    [InlineData("{\"schema\":2,\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\",\"action\":\"update\",\"fromVersion\":\"v2026.12.1.0.1\",\"targetVersion\":\"v2026.12.12.0.88; rm -rf /\",\"targetChannel\":\"nightly\",\"requestedAt\":\"2026-12-01T14:05:00Z\",\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"}}", "invalid:targetVersion")]
    [InlineData("{\"schema\":2,\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\",\"action\":\"update\",\"fromVersion\":\"v2026.12.1.0.1\",\"targetVersion\":\"v2026.12.12\",\"targetChannel\":\"nightly\",\"requestedAt\":\"2026-12-01T14:05:00Z\",\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"}}", "invalid:targetVersion")]
    [InlineData("not json", "not_json")]
    // An app of protocol 1 (PostgreSQL) writes schema 1: this updater (protocol 2) refuses it before anything happens. The
    // app of protocol 1 never sends one to it anyway (it reads the heartbeat's protocol 2 as updater_too_new).
    [InlineData("{\"schema\":1,\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\",\"action\":\"update\",\"fromVersion\":\"v2026.12.1.0.1\",\"targetVersion\":\"v2026.12.12.0.88\",\"targetChannel\":\"nightly\",\"requestedAt\":\"2026-12-01T14:05:00Z\",\"requestedBy\":{\"userId\":1,\"userName\":\"admin\"}}", "schema_unsupported:schema")]
    public void Malformed_requests_are_invalid(string json, string reason)
    {
        var s = new Scenario();
        var refusal = Reader(s).Check(Encoding.UTF8.GetBytes(json)).Refusal!;
        Assert.Equal(Codes.RequestInvalid, refusal.Code);
        Assert.Equal([reason], refusal.Params);
    }

    [Fact]
    public void Replay_of_a_known_run_is_refused()
    {
        var s = new Scenario();
        var request = s.Request();
        s.Fs.CreateDirectory("/state/runs/" + request.Id);
        Assert.Equal(Codes.RequestReplayed, Reader(s).Check(Serialize(request)).Refusal!.Code);
    }

    [Fact]
    public void Replay_after_the_run_record_was_pruned_is_still_refused()
    {
        var s = new Scenario();
        var request = s.Request();
        Reader(s).Remember(request.Id);
        Assert.Equal(Codes.RequestReplayed, Reader(s).Check(Serialize(request)).Refusal!.Code);
    }

    [Theory]
    [InlineData(-11)]   // older than 10 minutes
    [InlineData(3)]     // more than 2 minutes in the future
    public void Stale_or_future_requests_expire(int minutes)
    {
        var s = new Scenario();
        var request = s.Request(at: s.Clock.UtcNow.AddMinutes(minutes));
        Assert.Equal(Codes.RequestExpired, Reader(s).Check(Serialize(request)).Refusal!.Code);
    }

    [Theory]
    [InlineData(-9)]
    [InlineData(1)]
    public void Requests_within_the_window_pass(int minutes)
    {
        var s = new Scenario();
        Assert.Null(Reader(s).Check(Serialize(s.Request(at: s.Clock.UtcNow.AddMinutes(minutes)))).Refusal);
    }

    [Fact]
    public async Task Refused_request_gets_a_status_file_and_changes_nothing()
    {
        var s = new Scenario();
        var request = s.Request(at: s.Clock.UtcNow.AddMinutes(-30));
        s.WriteRequest(request);
        var service = new UpdaterService(s.Services());
        Assert.Null(await service.PollOnceAsync());

        var status = s.PublicStatus()!;
        Assert.Equal(RunStates.Refused, status.State);
        Assert.Equal(request.Id, status.RunId);
        Assert.Equal(Codes.RequestExpired, status.Error!.Code);
        Assert.Empty(s.InvalidStatusWrites);
        Assert.DoesNotContain(s.Docker.Calls, c => !c.StartsWith("version", StringComparison.Ordinal) && !c.StartsWith("inspect", StringComparison.Ordinal)
                                                   && !c.StartsWith("ps", StringComparison.Ordinal) && !c.StartsWith("compose_config", StringComparison.Ordinal)
                                                   && !c.StartsWith("image_inspect", StringComparison.Ordinal));
        Assert.Contains("request_expired", s.RunLog(request.Id));
        Assert.True(Reader(s).Seen(request.Id));
    }

    [Fact]
    public async Task Replayed_request_does_not_touch_the_record_of_the_original_run()
    {
        var s = new Scenario();
        var request = s.Request();
        s.WriteRequest(request);
        var service = new UpdaterService(s.Services());
        var first = await service.PollOnceAsync();
        Assert.Equal(RunStates.Succeeded, first!.State);
        var record = s.Fs.Text($"/state/runs/{request.Id}/status.json");

        s.WriteRequest(request with { RequestedAt = s.Clock.UtcNow });
        Assert.Null(await service.PollOnceAsync());
        Assert.Equal(Codes.RequestReplayed, s.PublicStatus()!.Error!.Code);
        Assert.Equal(record, s.Fs.Text($"/state/runs/{request.Id}/status.json"));
        Assert.Equal(1, s.Docker.Calls.Count(c => c.StartsWith("pull " + Scenario.Repo + ":", StringComparison.Ordinal)));   // the updater image pull of the cleanup is not counted
    }

    [Fact]
    public async Task Request_with_an_unreadable_id_writes_no_status()
    {
        var s = new Scenario();
        s.Fs.Put("/update/request.json", "{\"schema\":1,\"id\":\"../../etc\"}");
        Assert.Null(await new UpdaterService(s.Services()).PollOnceAsync());
        Assert.Null(s.Fs.Text("/update/status.json"));
        Assert.False(s.Fs.FileExists("/update/request.json"));
    }

    [Fact]
    public void Peek_reads_only_well_formed_values()
    {
        var peek = RequestReader.Peek(Encoding.UTF8.GetBytes("{\"id\":\"3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11\",\"fromVersion\":\"v1\",\"targetVersion\":\"v2026.12.12.0.88\"}"));
        Assert.Equal("3f0c9a52-6c0e-4a4e-9d55-7a1d2b9c0e11", peek.Id);
        Assert.Null(peek.FromVersion);
        Assert.Equal("v2026.12.12.0.88", peek.TargetVersion);
        Assert.Equal(new RequestPeek(null, null, null), RequestReader.Peek([0]));
    }
}
