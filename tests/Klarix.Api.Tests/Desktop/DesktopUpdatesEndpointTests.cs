using System.Net;
using System.Net.Http.Json;
using Klarix.Api.Data.Sqlite.Backups;
using Klarix.Api.Desktop;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using static Klarix.Api.Tests.Desktop.DesktopUpdateRig;

namespace Klarix.Api.Tests.Desktop;

// The program's update endpoints on the real app (desktop edition, fake program): who may call them, what they answer
// without a package, and for a copy that cannot update itself.
[Collection(DesktopCollection.Name)]
public sealed class DesktopUpdatesEndpointTests(DesktopUpdatesEndpointTests.App app) : IClassFixture<DesktopUpdatesEndpointTests.App>
{
    public sealed class App : DesktopApp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly (string Method, string Path, object Body)[] Endpoints =
    [
        ("POST", "/api/updates/desktop/download", new { }),
        ("POST", "/api/updates/desktop/restart", new { confirmRunningWork = false }),
        ("PUT", "/api/updates/desktop/apply-on-exit", new { enabled = true }),
    ];

    public static TheoryData<string, string> Routes()
    {
        var data = new TheoryData<string, string>();
        foreach (var (method, path, _) in Endpoints) data.Add(method, path);
        return data;
    }

    private static HttpRequestMessage Request(string method, string path, object? body) =>
        new(new HttpMethod(method), path) { Content = body is null ? null : JsonContent.Create(body) };

    private static object BodyOf(string path) => Endpoints.First(e => e.Path == path).Body;

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Only_an_administrator_may_use_them(string method, string path)
    {
        await app.AdminTokenAsync();
        await app.CreateUserAsync("normaler-nutzer-" + Math.Abs(path.GetHashCode()));

        using var anonymous = app.Client(sourceAddress: DesktopApp.NextSourceAddress());
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(Request(method, path, BodyOf(path)), Ct)).StatusCode);

        var (token, _) = await app.LoginAsync("normaler-nutzer-" + Math.Abs(path.GetHashCode()), DesktopApp.UserPassword);
        using var user = app.Client(token, sourceAddress: DesktopApp.NextSourceAddress());
        await (await user.SendAsync(Request(method, path, BodyOf(path)), Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.AdminRequired);
        Assert.Empty(app.Host.Prepared);
        Assert.Equal(0, app.Host.CloseAndApplyCalls);
        Assert.Empty(app.Host.ApplyOnExitCalls);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task A_request_without_the_csrf_header_is_refused(string method, string path)
    {
        using var client = app.Client(await app.AdminTokenAsync(), csrf: false, sourceAddress: DesktopApp.NextSourceAddress());
        await (await client.SendAsync(Request(method, path, BodyOf(path)), Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.CsrfHeaderMissing);
    }

    [Fact]
    public async Task Without_the_window_cookie_they_are_not_reachable_at_all()
    {
        using var client = app.Client(await app.AdminTokenAsync(), windowCookie: false, sourceAddress: DesktopApp.NextSourceAddress());
        await (await client.PostAsJsonAsync("/api/updates/desktop/restart", new { }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.DesktopAccessDenied);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task A_copy_that_cannot_update_itself_answers_not_supported(string method, string path)
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.NotInstalled;
        using var client = await app.AdminClientAsync();

        var body = await (await client.SendAsync(Request(method, path, BodyOf(path)), Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopNotSupported);

        Assert.Contains("nicht mit dem Setup installiert", body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task The_state_of_an_unsupported_copy_names_the_reason_and_the_check_does_not_ask_the_source()
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.NotInstalled;
        using var client = app.Client(await app.AdminTokenAsync(), sourceAddress: DesktopApp.NextSourceAddress());

        // The manual check must not reach out (no network in the tests): the status is "disabled".
        var status = await (await client.PostAsync("/api/updates/check", null, Ct)).JsonAsync();

        Assert.Equal("disabled", status.GetProperty("status").GetString());
        Assert.Equal("not-installed", status.GetProperty("disabledReason").GetString());
        Assert.Equal("windows-desktop", status.GetProperty("platform").GetString());
        Assert.Equal("none", status.GetProperty("install").GetProperty("mode").GetString());
        var desktop = status.GetProperty("desktop");
        Assert.Equal("unsupported", desktop.GetProperty("state").GetString());
        Assert.Equal("not-installed", desktop.GetProperty("unsupportedReason").GetString());
        Assert.False(status.GetProperty("updateAvailable").GetBoolean());
    }

    [Fact]
    public async Task Without_a_downloaded_package_there_is_nothing_to_install_or_retry()
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.Supported;
        using var client = await app.AdminClientAsync();

        var status = await (await client.GetAsync("/api/updates", Ct)).JsonAsync();
        Assert.Equal("idle", status.GetProperty("desktop").GetProperty("state").GetString());
        Assert.Equal("desktop", status.GetProperty("install").GetProperty("mode").GetString());
        Assert.Equal("nightly", status.GetProperty("checkChannel").GetString());

        await (await client.PostAsJsonAsync("/api/updates/desktop/download", new { }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopNoPackage);
        await (await client.PostAsJsonAsync("/api/updates/desktop/restart", new { }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopNoPackage);
        // No body at all is the same as "confirmRunningWork": false.
        await (await client.PostAsync("/api/updates/desktop/restart", null, Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopNoPackage);
        await (await client.PutAsJsonAsync("/api/updates/desktop/apply-on-exit", new { enabled = true }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopNoPackage);
        // Taking back a wish that does not exist is not an error.
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/updates/desktop/apply-on-exit", new { enabled = false }, Ct)).StatusCode);
        Assert.Equal(0, app.Host.CloseAndApplyCalls);
        Assert.Empty(app.Host.Prepared);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"enabled":null}""")]
    [InlineData("""{"enabled":"yes"}""")]
    public async Task The_wish_needs_a_boolean(string body)
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.Supported;
        using var client = await app.AdminClientAsync();

        var response = await client.PutAsync("/api/updates/desktop/apply-on-exit", new StringContent(body, System.Text.Encoding.UTF8, "application/json"), Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task The_restart_confirmation_needs_a_boolean()
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.Supported;
        using var client = await app.AdminClientAsync();

        var response = await client.PostAsync("/api/updates/desktop/restart",
            new StringContent("""{"confirmRunningWork":"yes"}""", System.Text.Encoding.UTF8, "application/json"), Ct);

        await response.ShouldBeErrorAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(0, app.Host.CloseAndApplyCalls);
    }

    // ---- step-up: installing needs the password re-check, like the server's one-click update ----

    public static TheoryData<string, string, string> StepUpRoutes() => new()
    {
        { "POST", "/api/updates/desktop/restart", """{"confirmRunningWork":false}""" },
        { "PUT", "/api/updates/desktop/apply-on-exit", """{"enabled":true}""" },
        // Taking the wish back asks as well: the endpoint as a whole is protected, the page asks once for both
        { "PUT", "/api/updates/desktop/apply-on-exit", """{"enabled":false}""" },
    };

    private static StringContent Json(string body) => new(body, System.Text.Encoding.UTF8, "application/json");

    [Theory]
    [MemberData(nameof(StepUpRoutes))]
    public async Task Installing_needs_the_step_up_and_nothing_reaches_the_program_without_it(string method, string path, string body)
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.Supported;
        var userName = "stufe-" + Math.Abs((method + path + body).GetHashCode());
        await app.CreateUserAsync(userName);
        var (userToken, _) = await app.LoginAsync(userName, DesktopApp.UserPassword);

        // No token at all
        using var bare = await app.AdminClientAsync(stepUp: false);
        var refused = await bare.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = Json(body) }, Ct);
        var error = await refused.ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.StepUpRequired);
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));

        // A token that was never issued
        using var forged = await app.AdminClientAsync(stepUp: false);
        forged.DefaultRequestHeaders.Add(StepUpService.HeaderName, new string('a', 64));
        await (await forged.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = Json(body) }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.StepUpRequired);

        // A real token of somebody else
        using var foreign = await app.AdminClientAsync(stepUp: false);
        foreign.DefaultRequestHeaders.Add(StepUpService.HeaderName, await app.StepUpAsync(userToken, DesktopApp.UserPassword, sourceAddress: DesktopApp.NextSourceAddress()));
        await (await foreign.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = Json(body) }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.StepUpRequired);

        Assert.Equal(0, app.Host.CloseAndApplyCalls);
        Assert.Empty(app.Host.ApplyOnExitCalls);
        Assert.Empty(app.Host.Prepared);
    }

    [Theory]
    [MemberData(nameof(StepUpRoutes))]
    public async Task With_the_step_up_the_request_goes_through_to_the_state_machine(string method, string path, string body)
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.Supported;
        using var client = await app.AdminClientAsync();

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = Json(body) }, Ct);

        // Past the step-up: nothing is downloaded in this test app, so what answers is the state machine (not 403), or "taking back nothing" (200)
        if (body.Contains("false") && path.EndsWith("apply-on-exit", StringComparison.Ordinal)) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        else await response.ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopNoPackage);
    }

    [Fact]
    public async Task The_retry_of_a_download_needs_no_step_up()
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.Supported;
        using var client = await app.AdminClientAsync(stepUp: false);

        // It is answered by the state machine ("nothing to retry"), not by the step-up
        await (await client.PostAsJsonAsync("/api/updates/desktop/download", new { }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopNoPackage);
    }

    [Fact]
    public async Task The_program_is_not_reached_for_the_server_only_updater_endpoints()
    {
        using var client = app.Client(await app.AdminTokenAsync(), sourceAddress: DesktopApp.NextSourceAddress());

        await (await client.PostAsJsonAsync("/api/updates/install", new { targetVersion = "v2099.1.5.1.1" }, Ct))
            .ShouldBeErrorAsync(HttpStatusCode.NotFound, ErrorCodes.DesktopNotAvailable);
    }
}

// The whole way on the real app: a package is found, downloaded, scheduled for the close, and finally installed with the
// pre-update backup. One test, because the last step closes the program for good.
[Collection(DesktopCollection.Name)]
public sealed class DesktopUpdateFlowTests(DesktopUpdateFlowTests.App app) : IClassFixture<DesktopUpdateFlowTests.App>
{
    public sealed class App : DesktopApp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_found_package_is_scheduled_and_installed_with_a_backup_first()
    {
        app.Host.UpdateSupport = DesktopUpdateSupport.Supported;
        using var client = await app.AdminClientAsync();
        var coordinator = app.App.Services.GetRequiredService<DesktopUpdateCoordinator>();

        coordinator.OfferFound(Offer(NightlyA, bytes: 7_654_321));
        await coordinator.DownloadCompletion;

        var status = await (await client.GetAsync("/api/updates", Ct)).JsonAsync();
        var desktop = status.GetProperty("desktop");
        Assert.Equal("ready", desktop.GetProperty("state").GetString());
        Assert.Equal("v2099.1.5.1.1", desktop.GetProperty("version").GetString());
        Assert.Equal("v2099.1.5.1.1 (α)", desktop.GetProperty("display").GetString());
        Assert.Equal("nightly", desktop.GetProperty("channel").GetString());
        Assert.Equal(7_654_321, desktop.GetProperty("bytesTotal").GetInt64());
        Assert.True(!desktop.TryGetProperty("error", out var error) || error.ValueKind == System.Text.Json.JsonValueKind.Null);
        Assert.Equal(new DesktopUpdateTarget(NightlyA, "nightly", "2099.1.5-alpha.1.1"), Assert.Single(app.Host.Prepared));

        // Without the password re-check nothing is booked and nothing is installed, though a package is ready
        using (var bare = await app.AdminClientAsync(stepUp: false))
        {
            await (await bare.PutAsJsonAsync("/api/updates/desktop/apply-on-exit", new { enabled = true }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.StepUpRequired);
            await (await bare.PostAsJsonAsync("/api/updates/desktop/restart", new { confirmRunningWork = true }, Ct)).ShouldBeErrorAsync(HttpStatusCode.Forbidden, ErrorCodes.StepUpRequired);
            Assert.False(app.Host.ApplyOnExit);
            Assert.Equal(0, app.Host.CloseAndApplyCalls);
            var still = await (await bare.GetAsync("/api/updates", Ct)).JsonAsync();
            Assert.Equal("ready", still.GetProperty("desktop").GetProperty("state").GetString());
        }

        // "Beim Beenden installieren" and back.
        var scheduled = await (await client.PutAsJsonAsync("/api/updates/desktop/apply-on-exit", new { enabled = true }, Ct)).JsonAsync();
        Assert.Equal("scheduled", scheduled.GetProperty("desktop").GetProperty("state").GetString());
        Assert.True(app.Host.ApplyOnExit);
        var unscheduled = await (await client.PutAsJsonAsync("/api/updates/desktop/apply-on-exit", new { enabled = false }, Ct)).JsonAsync();
        Assert.Equal("ready", unscheduled.GetProperty("desktop").GetProperty("state").GetString());
        Assert.False(app.Host.ApplyOnExit);

        // Running bank work: the restart asks again first.
        app.App.Services.GetRequiredService<SyncStateService>().Create(userId: 1, connectionId: 1);
        var refused = await client.PostAsJsonAsync("/api/updates/desktop/restart", new { confirmRunningWork = false }, Ct);
        var refusal = await refused.ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopRunningWork);
        Assert.Contains("Bankabfrage", refusal.GetProperty("message").GetString());
        Assert.Equal(0, app.Host.CloseAndApplyCalls);

        // The restart: the backup exists when the program is told to close.
        var backups = Path.Combine(app.App.Services.GetRequiredService<IDatabaseBackup>().Folder, "manual");
        var backupExisted = false;
        app.Host.OnCloseAndApply = () => backupExisted = Directory.Exists(backups) && Directory.GetFiles(backups, "*before-update*.db").Length == 1;
        var accepted = await client.PostAsJsonAsync("/api/updates/desktop/restart", new { confirmRunningWork = true }, Ct);

        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.True(backupExisted, "the pre-update backup must exist before the program closes");
        Assert.Equal(1, app.Host.CloseAndApplyCalls);
        Assert.Equal("ready", (await accepted.JsonAsync()).GetProperty("desktop").GetProperty("state").GetString());

        // The audit row names who asked, and a second click does nothing.
        var log = await (await client.GetAsync("/api/activity-log?action=UpdateRequested&pageSize=50", Ct)).Content.ReadAsStringAsync(Ct);
        Assert.Contains("Windows-Programm", log);
        Assert.Contains("v2099.1.5.1.1", log);
        await (await client.PostAsJsonAsync("/api/updates/desktop/restart", new { confirmRunningWork = true }, Ct))
            .ShouldBeErrorAsync(HttpStatusCode.Conflict, ErrorCodes.UpdateDesktopInProgress);
        Assert.Equal(1, app.Host.CloseAndApplyCalls);
    }
}

// The server edition has none of these endpoints.
public sealed class ServerDesktopUpdatesTests(DefaultApp app) : IClassFixture<DefaultApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("POST", "/api/updates/desktop/download")]
    [InlineData("POST", "/api/updates/desktop/restart")]
    [InlineData("PUT", "/api/updates/desktop/apply-on-exit")]
    public async Task The_endpoints_do_not_exist_on_the_server(string method, string path)
    {
        using var client = app.Client();
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { enabled = true }) };

        await (await client.SendAsync(request, Ct)).ShouldBeErrorAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_server_status_has_no_program_state_and_still_names_its_platform()
    {
        using var client = app.Client(bearer: await app.AdminTokenAsync());

        var status = await (await client.GetAsync("/api/updates", Ct)).JsonAsync();

        Assert.True(!status.TryGetProperty("desktop", out var desktop) || desktop.ValueKind == System.Text.Json.JsonValueKind.Null);
        Assert.NotEqual("windows-desktop", status.GetProperty("platform").GetString());
        Assert.NotEqual("windows", status.GetProperty("platform").GetString());
    }
}
