using System.Reflection;
using Klarix.Api.Versioning;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// What the app side relies on in the exchange folder.
public sealed class AppContractTests
{
    [Fact]
    public void Updater_writes_exactly_the_codes_the_app_knows()
    {
        var ours = typeof(Codes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Order(StringComparer.Ordinal);
        // Protocol 2 has no database server: the two codes about it come from updaters of protocol 1 only.
        Assert.Equal(UpdaterErrorCodes.All.Except(UpdaterErrorCodes.OnlyProtocol1).Order(StringComparer.Ordinal), ours);
    }

    [Fact]
    public async Task First_status_follows_the_claim_before_any_docker_call()
    {
        var s = new Scenario();
        var request = s.Request();
        s.WriteRequest(request);
        UpdateRunStatus? first = null;
        var callsAtFirstWrite = -1;
        var validate = s.Fs.OnWrite;
        s.Fs.OnWrite = (path, bytes) =>
        {
            validate?.Invoke(path, bytes);
            if (path != "/update/status.json" || first is not null) return;
            first = ParseStatus(bytes).Value;
            callsAtFirstWrite = s.Docker.Calls.Count;
        };

        await new UpdaterService(s.Services()).PollOnceAsync();

        Assert.Equal(0, callsAtFirstWrite);
        Assert.NotNull(first);
        Assert.Equal(request.Id, first.RunId);
        Assert.Equal(RunStates.Running, first.State);
        Assert.Equal(9, first.StepCount);
        Assert.Equal(StepIds.Forward.Select(f => f.Id), first.Steps.Select(x => x.Id));
        Assert.Equal(request.FromVersion, first.FromVersion);
        Assert.Equal(request.TargetVersion, first.TargetVersion);
    }

    [Fact]
    public async Task Terminal_status_stays_until_the_next_request_and_is_never_reset_to_idle()
    {
        var s = new Scenario();
        s.Probe.Unhealthy.Add(Scenario.NewImage);
        var service = new UpdaterService(s.Services());
        var first = s.Request();
        s.WriteRequest(first);
        await service.PollOnceAsync();
        Assert.Equal(RunStates.RolledBack, s.PublicStatus()!.State);

        // Nothing waiting: the result of the last run stays readable for the app.
        Assert.Null(await service.PollOnceAsync());
        Assert.Equal(first.Id, s.PublicStatus()!.RunId);
        Assert.Equal(RunStates.RolledBack, s.PublicStatus()!.State);

        // The next request replaces it.
        s.Probe.Unhealthy.Clear();
        s.Clock.UtcNow = s.Clock.UtcNow.AddMinutes(5);
        var second = s.Request();
        s.WriteRequest(second);
        await service.PollOnceAsync();
        Assert.Equal(second.Id, s.PublicStatus()!.RunId);
        Assert.Equal(RunStates.Succeeded, s.PublicStatus()!.State);
        Assert.DoesNotContain(RunStates.Idle, s.StatusStates);
        Assert.True(s.Fs.FileExists($"/update/runs/{first.Id}.log"));
        Assert.True(s.Fs.FileExists($"/update/runs/{second.Id}.log"));
    }

    [Fact]
    public async Task Request_of_another_user_is_dropped_without_stopping_the_service()
    {
        // The app writes request.json with mode 600; an updater with another PUID cannot read it.
        var s = new Scenario();
        s.WriteRequest(s.Request());
        s.Fs.OnRead = p => p.Contains("/.claimed-", StringComparison.Ordinal) ? new UnauthorizedAccessException("Access denied") : null;
        Assert.Null(await new UpdaterService(s.Services()).PollOnceAsync());
        Assert.False(s.Fs.FileExists("/update/request.json"));
        Assert.DoesNotContain(s.Fs.ListFiles("/update"), f => f.Contains(".claimed-", StringComparison.Ordinal));
        Assert.Contains("PUID", s.Stdout.ToString());
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("stop", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Request_that_cannot_be_claimed_is_left_for_the_app_to_withdraw()
    {
        var s = new Scenario();
        s.WriteRequest(s.Request());
        s.Fs.OnMove = p => p == "/update/request.json" ? new UnauthorizedAccessException("Permission denied") : null;
        Assert.Null(await new UpdaterService(s.Services()).PollOnceAsync());
        Assert.True(s.Fs.FileExists("/update/request.json"));
        Assert.Null(s.PublicStatus());
        Assert.Contains("kann nicht übernommen werden", s.Stdout.ToString());
    }
}
