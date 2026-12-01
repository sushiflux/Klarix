using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Updater.Docker;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Run;

namespace Klarix.Updater.Health;

// What "healthy" means after a start: the app container runs the expected image ID, its
// RestartCount does not grow, GET /api/health answers 200 and GET /api/version reports the expected
// version; all of that keeps holding for the stability window. Polls every PollInterval until the timeout.
public sealed class HealthWatcher(IDocker docker, IAppProbe probe, IClock clock, UpdaterOptions options)
{
    public sealed record Expectation(string ImageId, string Version, string? Channel);

    public async Task WaitHealthyAsync(string project, Expectation expected, TimeSpan timeout, Action<string> log, CancellationToken ct = default)
    {
        var started = clock.UtcNow;
        var deadline = started + timeout;
        DateTime? stableSince = null;
        int? baselineRestarts = null;
        string? lastProblem = null;

        while (true)
        {
            var problem = await CheckOnceAsync(project, expected, baselineRestarts, ct).ConfigureAwait(false);
            if (problem.Restarts is { } r) baselineRestarts ??= r;

            if (problem.Fatal is { } fatal) throw fatal;
            if (problem.Text is null)
            {
                stableSince ??= clock.UtcNow;
                if (clock.UtcNow - stableSince >= options.StabilityWindow)
                {
                    log(string.Create(CultureInfo.InvariantCulture,
                        $"Gesundheitsprüfung bestanden: {expected.Version} läuft seit {(int)(clock.UtcNow - stableSince.Value).TotalSeconds} s stabil."));
                    return;
                }
            }
            else
            {
                if (stableSince is not null || problem.Text != lastProblem) log("Gesundheitsprüfung: " + problem.Text);
                stableSince = null;
                lastProblem = problem.Text;
            }

            if (clock.UtcNow >= deadline)
                throw StepFailure.WithDetail(Codes.HealthTimeout, "Last observation: " + (lastProblem ?? "the stability window was not completed"),
                    ((int)timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture));
            await clock.Delay(options.PollInterval, ct).ConfigureAwait(false);
        }
    }

    private sealed record Observation(string? Text, int? Restarts, StepFailure? Fatal);

    private async Task<Observation> CheckOnceAsync(string project, Expectation expected, int? baselineRestarts, CancellationToken ct)
    {
        ContainerInfo? container;
        try
        {
            var ids = await docker.FindContainersAsync(project, options.AppService, ct).ConfigureAwait(false);
            container = ids.Count == 1 ? await docker.InspectContainerAsync(ids[0], ct).ConfigureAwait(false) : null;
        }
        catch (DockerException ex)
        {
            return new Observation("Docker antwortet nicht (" + ex.Reason + ")", null, null);
        }
        if (container is null) return new Observation("kein App-Container gefunden", null, null);
        if (container.ImageId != expected.ImageId)
            return new Observation(null, null, StepFailure.WithDetail(Codes.StartFailed,
                $"The app container runs image {container.ImageId}, expected {expected.ImageId}.", "image_differs"));
        if (baselineRestarts is { } baseline && container.RestartCount > baseline)
            return new Observation(null, container.RestartCount, StepFailure.WithDetail(Codes.StartFailed,
                $"The app container restarted (RestartCount {baseline} -> {container.RestartCount}).", "restarting"));
        if (!container.Running) return new Observation("Container läuft nicht", container.RestartCount, null);

        var result = await probe.ProbeAsync(ct).ConfigureAwait(false);
        if (result.Version is { } v)
        {
            var versionOk = v.EntryVersion == expected.Version || (expected.Version.Split('.').Length == 5 && v.Version == expected.Version);
            var channelOk = expected.Channel is null || v.Channel == expected.Channel;
            if (!versionOk || !channelOk)
                return new Observation(null, container.RestartCount, StepFailure.WithDetail(Codes.VersionMismatch,
                    $"/api/version: version {v.Version}, releaseVersion {v.ReleaseVersion}, channel {v.Channel}.",
                    expected.Version, v.EntryVersion));
        }
        if (!result.Healthy) return new Observation("/api/health antwortet nicht mit 200", container.RestartCount, null);
        if (result.Version is null) return new Observation("/api/version antwortet nicht", container.RestartCount, null);
        return new Observation(null, container.RestartCount, null);
    }
}
