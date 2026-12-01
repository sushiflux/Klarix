using System.Text.Json.Nodes;
using Klarix.Api.Versioning;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests.Security;

// Delta pentest 2026-12-01: the run records in /state/runs are private to the updater, and the recovery (including its defence
// for a "running" record without a lock) and the retention decide by them. A request in /update that is not even valid must
// therefore never reach the record of an earlier run: before the fix, an invalid request that carried the id of a finished run
// (the app knows every id, it wrote the requests) overwrote that run's status.json with "refused" and appended to its run.log.
// A succeeded run turned "refused" in this way also lost the protection of its pre-update dump in the retention.
public sealed class RunRecordSecurityTests
{
    // The JSON of a valid request plus one field the protocol does not know: refused as request_invalid, id still readable.
    private static byte[] InvalidCopyOf(UpdateRequest request)
    {
        var node = JsonNode.Parse(Serialize(request))!.AsObject();
        node["extra"] = 1;
        return System.Text.Encoding.UTF8.GetBytes(node.ToJsonString());
    }

    [Fact]
    public async Task An_invalid_request_with_the_id_of_a_finished_run_leaves_that_runs_record_alone()
    {
        var s = new Scenario();
        var request = s.Request();
        s.WriteRequest(request);
        var service = new UpdaterService(s.Services());
        Assert.Equal(RunStates.Succeeded, (await service.PollOnceAsync())!.State);
        var record = s.Fs.Text($"/state/runs/{request.Id}/status.json");
        var runLog = s.RunLog(request.Id);
        var rollback = s.Fs.Text($"/state/runs/{request.Id}/rollback.json");

        s.Fs.Put("/update/request.json", InvalidCopyOf(request with { RequestedAt = s.Clock.UtcNow }));
        Assert.Null(await service.PollOnceAsync());

        // The app still learns that the request was refused, and why ...
        var shared = s.PublicStatus()!;
        Assert.Equal(RunStates.Refused, shared.State);
        Assert.Equal(Codes.RequestInvalid, shared.Error!.Code);
        // ... but the record of the earlier run is exactly what that run wrote.
        Assert.Equal(record, s.Fs.Text($"/state/runs/{request.Id}/status.json"));
        Assert.Equal(runLog, s.RunLog(request.Id));
        Assert.Equal(rollback, s.Fs.Text($"/state/runs/{request.Id}/rollback.json"));
        Assert.Empty(s.InvalidStatusWrites);
    }

    [Fact]
    public async Task An_invalid_request_with_a_new_id_still_gets_its_own_record()
    {
        var s = new Scenario();
        var request = s.Request();
        s.Fs.Put("/update/request.json", InvalidCopyOf(request));
        Assert.Null(await new UpdaterService(s.Services()).PollOnceAsync());

        var own = s.Fs.Text($"/state/runs/{request.Id}/status.json");
        Assert.NotNull(own);
        Assert.Equal(RunStates.Refused, ParseStatus(own!).Value!.State);
        Assert.Contains("request_invalid", s.RunLog(request.Id));
    }
}
