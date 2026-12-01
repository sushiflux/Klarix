using Klarix.Updater.Docker;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;

namespace Klarix.Updater.Tests;

// A stop (SIGTERM) while the start-up readiness check runs used to be logged as
// "nicht bereit: updater.project_mismatch (timeout)": the process runner reported the caller's
// cancellation as a timeout of the docker call.
public sealed class ShutdownDuringStartTests
{
    [Fact]
    public async Task Stop_during_the_readiness_check_is_no_not_ready_reason()
    {
        var s = new Scenario();
        using var cts = new CancellationTokenSource();
        // The stop arrives while the Compose step (after "docker version" succeeded) is running.
        s.Docker.FailOn["inspect"] = () => { cts.Cancel(); return new OperationCanceledException(cts.Token); };
        var heartbeat = new Heartbeat(s.Services());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => heartbeat.RefreshAsync(cts.Token));

        Assert.DoesNotContain("nicht bereit", s.Stdout.ToString());
        Assert.DoesNotContain("project_mismatch", s.Stdout.ToString());
        Assert.NotEqual(Codes.ProjectMismatch, heartbeat.NotReadyCode);
    }

    [Fact]
    public async Task Service_stopped_while_starting_ends_quietly_without_a_heartbeat()
    {
        var s = new Scenario();
        using var cts = new CancellationTokenSource();
        s.Docker.FailOn["version"] = () => { cts.Cancel(); return new OperationCanceledException(cts.Token); };

        await new UpdaterService(s.Services()).RunAsync(cts.Token);

        var log = s.Stdout.ToString();
        Assert.Contains("während des Starts gestoppt", log);
        Assert.DoesNotContain("nicht bereit", log);
        Assert.False(s.Fs.FileExists("/update/updater.json"));
    }

    [Fact]
    public async Task Process_runner_reports_a_stop_as_cancellation_not_as_timeout()
    {
        if (OperatingSystem.IsWindows()) return; // needs "sleep"
        var spec = new ProcessSpec("/bin/sleep", ["30"], new Dictionary<string, string>(), TimeSpan.FromSeconds(30));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ProcessRunner().RunAsync(spec, cts.Token));
    }

    [Fact]
    public async Task Process_runner_still_reports_its_own_timeout()
    {
        if (OperatingSystem.IsWindows()) return;
        var spec = new ProcessSpec("/bin/sleep", ["30"], new Dictionary<string, string>(), TimeSpan.FromMilliseconds(200));

        var result = await new ProcessRunner().RunAsync(spec, CancellationToken.None);

        Assert.True(result.TimedOut);
        Assert.False(result.Ok);
    }
}
