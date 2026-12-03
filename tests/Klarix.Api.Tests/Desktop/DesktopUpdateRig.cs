using System.Net;
using System.Text;
using System.Text.Json;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Desktop;
using Klarix.Api.Hosting;
using Klarix.Api.Services;
using Klarix.Api.Tests.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Tests.Versioning;
using Klarix.Api.Versioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Desktop;

// The update parts of the Windows program without the whole app: the real UpdateCheckService and DesktopUpdateCoordinator
// wired like KlarixHost wires them, a scripted release list instead of GitHub, a fake program (FakeDesktopHost) and a fake
// backup. The running build is the one of version.txt: the test class swaps it (BaseDirFile) before it creates the rig.
public sealed class DesktopUpdateRig : IDisposable
{
    public const string Running = "v2026.11.12.13.557";
    public const string RunningFile = "v2026.11.12\nv2026.11.12.13.557\n";

    // Releases far newer than the running build; the tag shapes are the ones the release workflow publishes.
    public const string NightlyA = "v2099.1.5.1.1-nightly";
    public const string NightlyB = "v2099.1.7.2.2-nightly";
    public const string NightlyC = "v2099.1.9.3.3-nightly";
    public const string ReleaseA = "v2099.1.6";

    private readonly SqliteDb _db = new();

    public DesktopUpdateRig(string buildChannel = "nightly", string installationChannel = "nightly",
        DesktopUpdateSupport support = DesktopUpdateSupport.Supported, bool desktop = true,
        IReadOnlyDictionary<string, string?>? extraConfig = null, Uri? testSource = null)
    {
        Host = new FakeDesktopHost { UpdateSupport = support };
        Backup = new FakeBackup();
        Lifetime = new FakeLifetime();
        Feed = new ReleaseFeed();

        var settings = new Dictionary<string, string?> { ["KLARIX_CHANNEL"] = buildChannel };
        foreach (var (k, v) in extraConfig ?? new Dictionary<string, string?>()) settings[k] = v;
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var version = new VersionService(new StubHostEnvironment(), config, NullLogger<VersionService>.Instance);
        Edition = desktop ? new EditionContext(KlarixEdition.Desktop) : EditionContext.Server;

        var provider = new ServiceCollection().AddSingleton<UpdateCheckService>(_ => Checks!).BuildServiceProvider();
        Provider = provider;
        if (desktop)
        {
            Coordinator = new DesktopUpdateCoordinator(
                Host, new DesktopRuntime(Path.GetTempPath(), installationChannel, buildChannel, 1, testSource), version, Backup, Syncs,
                provider, Lifetime, NullLogger<DesktopUpdateCoordinator>.Instance);
        }
        Checks = new UpdateCheckService(Feed, _db.Factory, version, config, NullLogger<UpdateCheckService>.Instance,
            null, Time, Edition, Coordinator);
        Coordinator?.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    public FakeDesktopHost Host { get; }
    public FakeBackup Backup { get; }
    public FakeLifetime Lifetime { get; }
    public ReleaseFeed Feed { get; }
    public SyncStateService Syncs { get; } = new();
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(UpdateTestData.Start));
    public EditionContext Edition { get; }
    public IServiceProvider Provider { get; }
    public UpdateCheckService Checks { get; }
    public DesktopUpdateCoordinator Coordinator { get; } = null!;

    public void Dispose() => _db.Dispose();

    // The admin setting "Updates prüfen": start | daily | weekly | manual.
    public void StoreFrequency(string frequency)
    {
        using var db = _db.Create();
        db.SystemSettings.Add(new Klarix.Api.Data.Models.SystemSetting { Key = AppSettingsService.Keys.UpdateCheckFrequency, Value = frequency });
        db.SaveChanges();
    }

    public DesktopUpdateDto State => Coordinator.Describe(Klarix.Api.Localization.UiLanguage.De);

    public static DesktopOffer Offer(string tag, long? bytes = 1000)
    {
        Assert.True(PackVersion.TryFromTag(tag, out var pack), tag);
        Assert.True(ReleaseOffers.TryParseTag(tag, out var offer), tag);
        return new DesktopOffer(tag, offer.Version, VersionService.Format(offer.Version, offer.Channel), offer.Channel, pack, bytes);
    }

    // Runs one manual check against the scripted list, a minute after the last one (the service keeps a gap between two requests).
    public async Task<UpdateStatusDto> CheckAsync(bool force = true)
    {
        Time.Advance(TimeSpan.FromMinutes(1));
        return await Checks.CheckAsync(force);
    }

    // Waits until the state is `state` (progress and download states change on another thread).
    public async Task<DesktopUpdateDto> UntilAsync(string state)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (State.State != state)
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"The state did not become {state}; it is {State.State}.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        return State;
    }

    // A script step of the fake program: waits for the test, then goes on (or throws).
    public sealed class Gate
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Exception? _failure;
        public Gate(Exception? failure = null) => _failure = failure;

        // Completed once the program is inside PrepareUpdateAsync for this step.
        public Task Started => _started.Task;
        public bool CancelledByHost { get; private set; }
        public void Release() => _release.TrySetResult();

        public async Task Step(DesktopUpdateTarget target, IProgress<DesktopDownloadProgress> progress, CancellationToken ct)
        {
            // The progress is reported before the test is told that the step runs: the continuation of the test runs on another
            // thread at once, and a test that reads the state right after `Started` must find the 42 percent already there.
            progress.Report(new DesktopDownloadProgress(42, false));
            _started.TrySetResult();
            try
            {
                await _release.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                CancelledByHost = true;
                throw;
            }
            if (_failure is not null) throw _failure;
            progress.Report(new DesktopDownloadProgress(100, true));
        }
    }

    public Gate Script(Exception? failure = null)
    {
        var gate = new Gate(failure);
        Host.PrepareScript.Enqueue(gate.Step);
        return gate;
    }
}

// The release list of the repository as GitHub would answer it; the test sets what is on the page.
public sealed class ReleaseFeed : IHttpClientFactory
{
    public int Requests;
    public List<Uri> Uris { get; } = [];
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public string Json { get; set; } = "[]";

    // A release list entry: `desktop` and `compose` say which edition's files the release page carries.
    public static string Release(string tag, bool desktop = true, bool compose = false, long nupkgBytes = 4_000_000, string? body = null, bool noAssetsProperty = false)
    {
        var assets = new List<object>();
        if (PackVersion.TryFromTag(tag, out var pack))
        {
            if (desktop)
            {
                assets.Add(new { name = pack.FeedAssetName, size = 600 });
                assets.Add(new { name = pack.FullPackageName, size = nupkgBytes });
                assets.Add(new { name = $"Klarix-Setup-{tag}.exe", size = 9_000_000 });
            }
        }
        if (compose) assets.Add(new { name = ReleaseOffers.ServerMarkerAsset, size = 700 });
        var entry = new Dictionary<string, object?>
        {
            ["tag_name"] = tag,
            ["published_at"] = "2099-01-05T10:00:00Z",
            ["html_url"] = $"https://github.com/sushiflux/Klarix/releases/tag/{tag}",
            ["body"] = body,
        };
        if (!noAssetsProperty) entry["assets"] = assets;
        return JsonSerializer.Serialize(entry);
    }

    public void Set(params string[] releases) => Json = "[" + string.Join(",", releases) + "]";

    public HttpClient CreateClient(string name) => new(new Handler(this));

    private sealed class Handler(ReleaseFeed feed) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref feed.Requests);
            lock (feed.Uris) feed.Uris.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(feed.Status) { Content = new StringContent(feed.Json, Encoding.UTF8, "application/json") });
        }
    }
}

public sealed class FakeBackup : IDatabaseBackup
{
    public string Folder => Path.Combine(Path.GetTempPath(), "klarix-fake-backups");
    public List<string> Reasons { get; } = [];
    public Exception? Failure { get; set; }

    // Runs inside CreateAsync (to see what had happened before the backup).
    public Action? OnCreate { get; set; }

    // The real backup awaits file work, so it finishes on another thread; a pause here does the same (and, like the real
    // one, captures the synchronization context of its caller).
    public TimeSpan Pause { get; set; }

    // The first call waits for this before it goes on (a backup that is still running when the program closes).
    public TaskCompletionSource? HoldFirstCall { get; set; }
    public int Calls { get; private set; }

    public async Task<BackupInfo> CreateAsync(string reason, CancellationToken cancellationToken = default)
    {
        int call;
        lock (Reasons) call = ++Calls;
        OnCreate?.Invoke();
        if (call == 1 && HoldFirstCall is { } hold) await hold.Task.WaitAsync(cancellationToken);
        if (Pause > TimeSpan.Zero) await Task.Delay(Pause, cancellationToken);
        if (Failure is { } failure) throw failure;
        lock (Reasons) Reasons.Add(reason);
        return new BackupInfo(Path.Combine(Folder, "manual", reason + ".db"), BackupKind.Manual, DateTime.UtcNow, 1);
    }

    public IReadOnlyList<BackupInfo> List() => [];
}

public sealed class FakeLifetime : IHostApplicationLifetime
{
    private readonly CancellationTokenSource _stopping = new();
    public CancellationToken ApplicationStarted => CancellationToken.None;
    public CancellationToken ApplicationStopping => _stopping.Token;
    public CancellationToken ApplicationStopped => CancellationToken.None;

    // The program closes normally.
    public void StopApplication() => _stopping.Cancel();
}
