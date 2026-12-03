using System.Net;
using Klarix.Api.Desktop;
using Klarix.Api.Hosting;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Klarix.Api.Tests.Desktop;

// The guard's decision table on its own (no server), and the checks KlarixHost makes on what the program hands over.
// In the desktop collection: some cases build a host, which must not overlap with the full-app test servers.
[Collection(DesktopCollection.Name)]
public sealed class DesktopGuardTests
{
    private const int Port = 51234;
    private static readonly string Token = TestSecrets.Hex(32);

    private static DesktopGuard Guard(int? devPort = null, ILogger? logger = null, TimeProvider? time = null) =>
        new(Port, devPort, Token, logger ?? NullLogger.Instance, time);

    private static DefaultHttpContext Request(string path, string host = "127.0.0.1:51234", string? cookie = null, IPAddress? remote = null)
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var ctx = new DefaultHttpContext { RequestServices = services };
        ctx.Request.Path = path;
        ctx.Request.Host = new HostString(host);
        ctx.Connection.RemoteIpAddress = remote ?? IPAddress.Loopback;
        if (cookie is not null) ctx.Request.Headers.Cookie = $"{DesktopGuard.CookieName}={cookie}";
        ctx.Response.Body = new MemoryStream();
        return ctx;
    }

    [Theory]
    [InlineData("/api/health", null, true)]
    [InlineData("/api/version", null, false)]
    [InlineData("/api/auth/login", null, false)]
    [InlineData("/", null, true)]
    [InlineData("/assets/app.js", null, true)]
    [InlineData("/handbuch/de/index.html", null, true)]
    [InlineData("/apiary", null, true)]          // not under /api
    public async Task Exact_host_decides_pages_and_health_the_cookie_decides_the_API(string path, string? cookie, bool admitted)
    {
        var ctx = Request(path, cookie: cookie);
        Assert.Equal(admitted, await Guard().AdmitAsync(ctx));
        if (!admitted) Assert.Equal(StatusCodes.Status403Forbidden, ctx.Response.StatusCode);
    }

    [Fact]
    public async Task The_right_cookie_opens_the_API()
    {
        Assert.True(await Guard().AdmitAsync(Request("/api/version", cookie: Token)));
    }

    [Fact]
    public async Task A_connection_from_another_address_is_refused_even_with_host_and_cookie()
    {
        var api = Request("/api/version", cookie: Token, remote: IPAddress.Parse("192.0.2.7"));
        Assert.False(await Guard().AdmitAsync(api));
        Assert.Equal(StatusCodes.Status403Forbidden, api.Response.StatusCode);

        var page = Request("/", remote: IPAddress.Parse("192.0.2.7"));
        Assert.False(await Guard().AdmitAsync(page));
        Assert.Equal(StatusCodes.Status400BadRequest, page.Response.StatusCode);
    }

    [Fact]
    public async Task The_IPv6_loopback_peer_is_a_loopback_connection_but_the_Host_must_still_match()
    {
        Assert.True(await Guard().AdmitAsync(Request("/", remote: IPAddress.IPv6Loopback)));
        Assert.False(await Guard().AdmitAsync(Request("/", host: "[::1]:51234", remote: IPAddress.IPv6Loopback)));
    }

    [Fact]
    public async Task The_development_frontend_host_is_accepted_only_when_given()
    {
        Assert.False(await Guard().AdmitAsync(Request("/", host: "127.0.0.1:5173")));
        Assert.True(await Guard(devPort: 5173).AdmitAsync(Request("/", host: "127.0.0.1:5173")));
        Assert.True(await Guard(devPort: 5173).AdmitAsync(Request("/api/version", host: "127.0.0.1:5173", cookie: Token)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg")]   // 'g'
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef")]   // upper case
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0")]  // 65
    public void Only_64_lower_case_hex_characters_are_a_token(string value)
    {
        Assert.False(DesktopGuard.IsWellFormedToken(value));
        Assert.Throws<ArgumentException>(() => new DesktopGuard(Port, null, value, NullLogger.Instance));
    }

    [Fact]
    public async Task A_refused_host_is_logged_once_per_ten_minutes()
    {
        var log = new CapturingLogger<DesktopGuard>();
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-03T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var guard = Guard(logger: log, time: time);

        await guard.AdmitAsync(Request("/", host: "evil.example"));
        await guard.AdmitAsync(Request("/", host: "evil.example"));
        time.Advance(TimeSpan.FromMinutes(9));
        await guard.AdmitAsync(Request("/", host: "evil.example"));
        Assert.Single(log.Entries);
        time.Advance(TimeSpan.FromMinutes(2));
        await guard.AdmitAsync(Request("/", host: "evil.example"));
        Assert.Equal(2, log.Entries.Count);
    }

    [Fact]
    public async Task A_missing_cookie_is_logged_without_any_value()
    {
        var log = new CapturingLogger<DesktopGuard>();
        var guard = Guard(logger: log);
        var wrong = TestSecrets.Hex(32);
        await guard.AdmitAsync(Request("/api/version", cookie: wrong));
        await guard.AdmitAsync(Request("/api/version", cookie: wrong));
        Assert.Single(log.Entries);
        Assert.DoesNotContain(wrong, log.Entries[0].Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, log.Entries[0].Message, StringComparison.Ordinal);
    }

    // ── What KlarixHost accepts from the program ────────────────────────────

    private static DesktopHostSettings Valid(TempDir dir) => new()
    {
        DataDirectory = dir.Path,
        FrontendPath = dir.Path,
        Port = Port,
        AccessToken = Token,
        BuildChannel = "release",
        InstallationChannel = "release",
        EncryptionKey = TestConfig.RandomSecret(),
        JwtSecret = TestConfig.RandomSecret(),
        Host = new FakeDesktopHost(),
    };

    public static TheoryData<string> BadSettings() =>
    [
        "token", "port", "devport", "relative-data", "channel", "installation-channel", "remote-source", "unc-source",
    ];

    [Theory]
    [MemberData(nameof(BadSettings))]
    public async Task Malformed_program_settings_are_refused_before_anything_starts(string what)
    {
        using var dir = new TempDir();
        var good = Valid(dir);
        var bad = what switch
        {
            "token" => Copy(good, accessToken: TestSecrets.Hex(16)),
            "port" => Copy(good, port: 0),
            "devport" => Copy(good, devPort: Port),
            "relative-data" => Copy(good, dataDirectory: "daten"),
            "channel" => Copy(good, buildChannel: "beta"),
            "installation-channel" => Copy(good, installationChannel: "dev"),
            "remote-source" => Copy(good, testSource: new Uri("http://192.0.2.4:8080/feed")),
            _ => Copy(good, testSource: new Uri(@"\\server\share\feed")),
        };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            KlarixHost.BuildAsync(new KlarixHostOptions { Edition = KlarixEdition.Desktop, Desktop = bad }, [], TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(dir.Path, "klarix.db")));
    }

    [Fact]
    public async Task The_desktop_edition_needs_its_settings_and_the_server_edition_takes_none()
    {
        using var dir = new TempDir();
        var ct = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ArgumentException>(() => KlarixHost.BuildAsync(new KlarixHostOptions { Edition = KlarixEdition.Desktop }, [], ct));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            KlarixHost.BuildAsync(new KlarixHostOptions { Edition = KlarixEdition.Server, Desktop = Valid(dir) }, [], ct));
    }

    [Fact]
    public async Task Weak_secrets_from_the_program_stop_the_start()
    {
        using var dir = new TempDir();
        var settings = Copy(Valid(dir), jwtSecret: "zu-kurz");
        var ex = await Assert.ThrowsAsync<KlarixStartupException>(() =>
            KlarixHost.BuildAsync(new KlarixHostOptions { Edition = KlarixEdition.Desktop, Desktop = settings }, [], TestContext.Current.CancellationToken));
        Assert.Equal("secrets.invalid", ex.Code);
        Assert.DoesNotContain("zu-kurz", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8123/", true)]
    [InlineData("http://127.0.0.1:8123/feed/", true)]
    [InlineData("file:///C:/Klarix/feed", true)]
    [InlineData("https://127.0.0.1:8123/", false)]
    [InlineData("http://localhost:8123/", false)]
    [InlineData("http://user:pw@127.0.0.1:8123/", false)]
    [InlineData("http://127.0.0.1:8123/?x=1", false)]
    [InlineData("http://192.0.2.4/", false)]
    [InlineData("file://server/share/feed", false)]
    [InlineData("ftp://127.0.0.1/", false)]
    public void Test_update_sources_are_loopback_http_or_a_local_folder(string uri, bool allowed)
    {
        if (!OperatingSystem.IsWindows() && uri.StartsWith("file:///C:", StringComparison.Ordinal)) return;   // drive paths are Windows paths
        Assert.Equal(allowed, DesktopConfiguration.IsAllowedTestSource(new Uri(uri)));
    }

    private static DesktopHostSettings Copy(DesktopHostSettings s, string? accessToken = null, int? port = null, int? devPort = null,
        string? dataDirectory = null, string? buildChannel = null, string? installationChannel = null, Uri? testSource = null,
        string? jwtSecret = null) => new()
    {
        DataDirectory = dataDirectory ?? s.DataDirectory,
        FrontendPath = s.FrontendPath,
        Port = port ?? s.Port,
        AccessToken = accessToken ?? s.AccessToken,
        BuildChannel = buildChannel ?? s.BuildChannel,
        InstallationChannel = installationChannel ?? s.InstallationChannel,
        EncryptionKey = s.EncryptionKey,
        JwtSecret = jwtSecret ?? s.JwtSecret,
        DevFrontendPort = devPort ?? s.DevFrontendPort,
        TestUpdateSource = testSource ?? s.TestUpdateSource,
        Host = s.Host,
    };
}
