using Klarix.Api.Versioning;
using Klarix.Updater.Health;
using Klarix.Updater.Release;
using Klarix.Updater.Run;

namespace Klarix.Updater.Tests.Fakes;

// The app as the updater's probe sees it: what /api/health and /api/version answer depends on which image
// the app container currently runs (and whether it runs at all).
public sealed class FakeProbe(FakeDocker docker) : IAppProbe
{
    // image id -> answer of /api/version
    public Dictionary<string, AppVersion> Versions { get; } = new(StringComparer.Ordinal);
    // image ids whose /api/health never answers 200 (e.g. the "broken" build listening on another port)
    public HashSet<string> Unhealthy { get; } = new(StringComparer.Ordinal);
    public int Calls { get; private set; }

    public Task<ProbeResult> ProbeAsync(CancellationToken ct = default)
    {
        Calls++;
        var app = docker.Containers.Values.FirstOrDefault(c => c.Service == "klarix");
        if (app is null || !app.Running || Unhealthy.Contains(app.ImageId)) return Task.FromResult(new ProbeResult(false, null));
        return Task.FromResult(new ProbeResult(true, Versions.GetValueOrDefault(app.ImageId)));
    }
}

public sealed class FakeReleaseSource : IReleaseSource
{
    public List<ReleaseOffer> Offers { get; } = [];
    public StepFailure? Failure { get; set; }
    public int Calls { get; private set; }

    public void Add(params string[] tags)
    {
        foreach (var tag in tags)
        {
            Assert.True(ReleaseOffers.TryParseTag(tag, out var offer), tag);
            Offers.Add(offer);
        }
    }

    public Task<IReadOnlyList<ReleaseOffer>> FetchAsync(CancellationToken ct = default)
    {
        Calls++;
        if (Failure is not null) throw Failure;
        return Task.FromResult<IReadOnlyList<ReleaseOffer>>(Offers.ToList());
    }
}
