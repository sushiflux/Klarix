using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Klarix.Api.Desktop;
using Klarix.Desktop.Hosting;
using Klarix.Desktop.Ui;
using Velopack;
using static Klarix.Desktop.Tests.UpdateTestSupport;

namespace Klarix.Desktop.Tests;

/// <summary>
/// The whole update path with the real parts and without a window or an installation: the real in-process server (desktop edition, own data
/// folder), the real host bridge and installer (a test locator in a temporary folder, a recorder instead of Velopack's updater), a local test
/// source that answers like GitHub (release list, feed, package). What it follows: the page's "window shown" signal starts the check, the check
/// finds the update, the host downloads and verifies it, the admin books or triggers the install with the password re-check, the backup is made, the
/// window closes, the server stops and the updater is handed the package. The step the real window and the real Update.exe do is not covered.
/// </summary>
[Collection("Process state")]
public sealed class DesktopUpdateIntegrationTests : IAsyncLifetime
{
    // Far newer than the running build, in the tag shape of a nightly
    private const string OfferTag = "v2099.1.5.1.1-nightly";
    private const string OfferPack = "2099.1.5-alpha.1.1";
    private const string RunningPack = "2026.12.13-alpha.0.80";

    private readonly TempFolder _temp = new();
    private readonly string _appId = "KlarixTest" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _password = $"Test-{Guid.NewGuid():N}-Aa1!";
    private readonly List<string> _applied = [];
    private LoopbackServer? _source;
    private IProgramServer? _server;
    private DesktopHostBridge? _host;
    private VelopackInstaller? _installer;
    private HttpClient? _http;
    private string? _cookie;
    private string? _token;
    private DesktopPaths? _paths;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var package = Package("a package of the invented offer");
        var name = PackageName(OfferPack, "nightly");
        var release = $$"""
            [{"tag_name":"{{OfferTag}}","name":"{{OfferTag}}","draft":false,"prerelease":true,
              "html_url":"https://github.com/sushiflux/Klarix/releases/tag/{{OfferTag}}","published_at":"2099-01-05T10:00:00Z","body":"Invented notes.",
              "assets":[{"name":"releases.nightly.json","size":300},{"name":"{{name}}","size":{{package.Length}}}]}]
            """;
        _source = new LoopbackServer(new Dictionary<string, byte[]>
        {
            ["repos/sushiflux/Klarix/releases"] = Encoding.UTF8.GetBytes(release),
            [$"{OfferTag}/releases.nightly.json"] = Feed(_appId, OfferPack, name, package),
            [$"{OfferTag}/{name}"] = package,
        });

        _paths = new DesktopPaths(Path.Combine(_temp.Path, "data"));
        _paths.EnsureWritable();
        var packages = Path.Combine(_temp.Path, "installed", "packages");
        _installer = new VelopackInstaller(Brand.RepositoryUrl, _source.Address, Locator(_appId, RunningPack, packages), null,
            (_, asset, restart) => _applied.Add($"{asset.Version}|{(restart ? "restart" : "exit")}"));
        _host = new DesktopHostBridge(_paths, new InstallState(true, @"C:\Programs\Klarix\current\Klarix.exe", RunningPack),
            new Autostart(new FileAutostartStore(_paths.AutostartTestFile), () => null), developmentRun: false, _installer);
        var launcher = new KlarixServerLauncher(new ServerStartOptions(_paths, new DesktopOptions(Dev: false, Smoke: false, Autostart: false), "nightly", "nightly", _host, new DpapiProtector(), _source.Address));
        _server = await launcher.StartAsync(new Progress<StartStage>(), Ct);

        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false }) { BaseAddress = _server.BaseUri, Timeout = TimeSpan.FromSeconds(60) };
        _cookie = $"{DesktopCookie.Name}={_server.Token}";
        using var setup = await SendAsync(HttpMethod.Post, "api/auth/setup", new { username = "pruefer", password = _password, displayName = "Pruefer", setupCode = "" });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        using var login = await SendAsync(HttpMethod.Post, "api/auth/login", new { username = "pruefer", password = _password });
        _token = (await login.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("token").GetString();
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null) await _server.StopAsync();
        _http?.Dispose();
        _source?.Dispose();
        _temp.Dispose();
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, string? stepUp = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("Cookie", _cookie);
        request.Headers.Add("X-Klarix-Request", "1");
        if (_token is not null) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _token);
        if (stepUp is not null) request.Headers.Add("X-Klarix-StepUp", stepUp);
        return _http!.SendAsync(request, Ct);
    }

    private async Task<JsonElement> DesktopStateAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, "api/updates");
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("desktop");
    }

    private async Task WaitForStateAsync(string state)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while ((await DesktopStateAsync()).GetProperty("state").GetString() != state)
        {
            if (DateTime.UtcNow > until) throw new TimeoutException($"The update state did not become {state}: {await DesktopStateAsync()}");
            await Task.Delay(100, Ct);
        }
    }

    private async Task<string> StepUpAsync()
    {
        using var response = await SendAsync(HttpMethod.Post, "api/auth/step-up", new { password = _password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("stepUpToken").GetString()!;
    }

    private async Task FindAndDownloadAsync()
    {
        // Before the page has said it is up nothing is checked
        Assert.Equal("idle", (await DesktopStateAsync()).GetProperty("state").GetString());
        Assert.Empty(_source!.Requests);

        _server!.NotifyWindowShown();
        await WaitForStateAsync("ready");
        var state = await DesktopStateAsync();
        // The version the page shows has no channel suffix
        Assert.Equal("v2099.1.5.1.1", state.GetProperty("version").GetString());
        Assert.Equal("nightly", state.GetProperty("channel").GetString());
        Assert.Contains("/repos/sushiflux/Klarix/releases", _source.Requests);
        Assert.Contains($"/{OfferTag}/releases.nightly.json", _source.Requests);
        Assert.Contains($"/{OfferTag}/{PackageName(OfferPack, "nightly")}", _source.Requests);
        Assert.True(_installer!.HasPrepared);
        // Downloaded, but never installed by itself
        Assert.Empty(_applied);
    }

    [Fact]
    public async Task The_restart_makes_the_backup_closes_the_window_and_hands_the_package_to_the_updater_after_the_server_stopped()
    {
        await FindAndDownloadAsync();
        var closes = 0;
        _host!.CloseForUpdateRequested += () => closes++;

        // The password re-check first
        using (var bare = await SendAsync(HttpMethod.Post, "api/updates/desktop/restart", new { confirmRunningWork = false }))
            Assert.Equal(HttpStatusCode.Forbidden, bare.StatusCode);
        Assert.Equal(0, closes);

        using var accepted = await SendAsync(HttpMethod.Post, "api/updates/desktop/restart", new { confirmRunningWork = false }, await StepUpAsync());

        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.Equal(1, closes);
        Assert.Single(Directory.GetFiles(Path.Combine(_paths!.BackupDirectory, "manual"), "*before-update*.db"));
        // The window now stops the server and only then starts the updater
        Assert.Empty(_applied);
        await _server!.StopAsync();
        Assert.True(_host.ApplyPreparedUpdate(restart: true));
        Assert.Equal([$"{OfferPack}|restart"], _applied);
    }

    [Fact]
    public async Task Install_on_exit_makes_the_backup_when_the_program_closes_and_applies_without_a_restart()
    {
        await FindAndDownloadAsync();

        using var scheduled = await SendAsync(HttpMethod.Put, "api/updates/desktop/apply-on-exit", new { enabled = true }, await StepUpAsync());

        Assert.Equal(HttpStatusCode.OK, scheduled.StatusCode);
        Assert.Equal("scheduled", (await DesktopStateAsync()).GetProperty("state").GetString());
        Assert.True(_host!.ApplyUpdateOnExit);
        // Nothing installs while the program keeps running, and no backup has been made yet
        Assert.False(Directory.Exists(Path.Combine(_paths!.BackupDirectory, "manual")) && Directory.GetFiles(Path.Combine(_paths.BackupDirectory, "manual"), "*before-update*").Length > 0);

        // The normal close: the server stops (the backend makes the backup while the database still works), then the window asks
        await _server!.StopAsync();
        Assert.Single(Directory.GetFiles(Path.Combine(_paths.BackupDirectory, "manual"), "*before-update*.db"));
        Assert.True(_host.ApplyUpdateOnExit, "the backup worked, so the booking stays");
        Assert.True(_host.ApplyPreparedUpdate(restart: false));
        Assert.Equal([$"{OfferPack}|exit"], _applied);
    }

    [Fact]
    public async Task Taking_the_booking_back_means_nothing_is_installed_when_the_program_closes()
    {
        await FindAndDownloadAsync();
        var stepUp = await StepUpAsync();
        using (await SendAsync(HttpMethod.Put, "api/updates/desktop/apply-on-exit", new { enabled = true }, stepUp)) { }
        using (var back = await SendAsync(HttpMethod.Put, "api/updates/desktop/apply-on-exit", new { enabled = false }, stepUp))
            Assert.Equal(HttpStatusCode.OK, back.StatusCode);

        await _server!.StopAsync();

        Assert.False(_host!.ApplyUpdateOnExit);
        Assert.False(Directory.Exists(Path.Combine(_paths!.BackupDirectory, "manual")) && Directory.GetFiles(Path.Combine(_paths.BackupDirectory, "manual"), "*before-update*").Length > 0);
        Assert.Empty(_applied);
    }
}
