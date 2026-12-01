using System.Net;
using System.Net.Http.Json;
using System.Text;
using Klarix.Api.Tests.Integration;
using Klarix.Api.Tests.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;

namespace Klarix.Api.Tests.Security;

// Pentest 2026-12-01: what a signed-in admin's browser (or a script holding the admin's token and step-up) can put
// into POST /api/updates/install, and what of it reaches /update/request.json, which the updater trusts as the app's word.
//   - Only the target version comes from the body; the starting version, channel, id and requester are the server's own.
//   - A target that is no plain ASCII version (look-alike digits, line breaks, white space, path or shell characters) is a
//     validation error and writes nothing.
//   - Two installs at the same moment write one request, never two.
public sealed class UpdateInstallSecurityTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string SuppliedId = "0f1e2d3c-4b5a-4968-8776-655443322110";

    private readonly UpdateInstallApp _app = new();

    public ValueTask InitializeAsync() => _app.InitializeAsync();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _app.Feed.DisposeAsync();
        _app.UpdateDir.Dispose();
    }

    private void FreshHeartbeat() => UpdateTestData.Write(_app.UpdateDir.Path, UpdateTestData.Heartbeat(DateTime.UtcNow, true, null));

    private async Task CheckAsync(string admin)
    {
        using var client = _app.Client(bearer: admin);
        (await client.PostAsync("/api/updates/check", null, Ct)).EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> PostRawAsync(string admin, string json)
    {
        using var client = _app.Client(bearer: admin);
        client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await _app.StepUpAsync(admin));
        return await client.PostAsync("/api/updates/install", new StringContent(json, Encoding.UTF8, "application/json"), Ct);
    }

    [Fact]
    public async Task Members_the_body_should_not_have_never_reach_the_request_file()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();
        await CheckAsync(admin);

        // Everything but targetVersion and confirmRunningWork is the server's: a lie about the starting version (to slip a
        // downgrade past the updater), another channel, a chosen id (to replay or collide) or another requester.
        var json = $$"""
            { "targetVersion": "{{UpdateInstallApp.Offer}}", "fromVersion": "v2000.1.0.0.0", "targetChannel": "release",
              "id": "{{SuppliedId}}", "requestedAt": "2000-01-01T00:00:00Z", "action": "rollback", "schema": 9,
              "requestedBy": { "userId": 99, "userName": "someone-else" } }
            """;
        var response = await PostRawAsync(admin, json);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var request = UpdateProtocol.ParseRequest(File.ReadAllBytes(_app.FolderFile(UpdateProtocol.RequestFileName))).Value!;
        Assert.NotEqual(SuppliedId, request.Id);
        Assert.Equal((await response.JsonAsync()).GetProperty("runId").GetString(), request.Id);
        Assert.Equal(_app.RunningVersion, request.FromVersion);
        Assert.Equal(UpdateInstallApp.Offer, request.TargetVersion);
        Assert.Equal("nightly", request.TargetChannel);
        Assert.Equal(KlarixApp.AdminUser, request.RequestedBy.UserName);
        Assert.NotEqual(99, request.RequestedBy.UserId);
        Assert.True(DateTime.UtcNow - request.RequestedAt < TimeSpan.FromMinutes(1));
        Assert.Equal("update", request.Action);
    }

    [Theory]
    [InlineData("v٢٠٩٩.1.5.1.1")]    // Arabic-Indic digits (\d would match them)
    [InlineData("v２０９９.1.5.1.1")]    // fullwidth digits
    [InlineData("v2099.1.5.1.1\n")]                      // a trailing line break ("$" would let it through)
    [InlineData("v2099.1.5.1.1\u0000")]
    [InlineData(" v2099.1.5.1.1")]                       // VersionId.TryParse trims, the check must not
    [InlineData("v2099.1.5.1.1 ")]
    [InlineData("V2099.1.5.1.1")]
    [InlineData("v2099.1.05.1.1")]                       // a leading zero would be a second spelling of the same version
    [InlineData("v2099.1.5.1.9999999999")]              // does not fit an int
    [InlineData("v2099.1.5.1.1/../../state")]
    [InlineData("v2099.1.5.1.1$(id)")]
    [InlineData("v2099.1.5.1.1‮")]                  // bidi override
    [InlineData("v2099.1.5.1")]                          // four segments
    public async Task A_target_that_only_looks_like_a_version_is_refused_and_writes_nothing(string target)
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();
        await CheckAsync(admin);

        var json = "{ \"targetVersion\": " + System.Text.Json.JsonSerializer.Serialize(target) + " }";
        var body = await (await PostRawAsync(admin, json)).ShouldBeErrorAsync(HttpStatusCode.BadRequest, "validation_failed");

        Assert.True(body.GetProperty("fields").TryGetProperty("targetVersion", out _));
        Assert.Equal([UpdateProtocol.HeartbeatFileName], Directory.GetFileSystemEntries(_app.UpdateDir.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Two_installs_at_the_same_moment_write_one_request()
    {
        PgTest.Require();
        var admin = await _app.AdminTokenAsync();
        FreshHeartbeat();
        await CheckAsync(admin);

        async Task<HttpResponseMessage> Install()
        {
            using var client = _app.Client(bearer: admin);
            client.DefaultRequestHeaders.Add("X-Klarix-StepUp", await _app.StepUpAsync(admin));
            return await client.PostAsJsonAsync("/api/updates/install", new { targetVersion = UpdateInstallApp.Offer }, Ct);
        }

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(Install, Ct)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Accepted);
        foreach (var refused in responses.Where(r => r.StatusCode != HttpStatusCode.Accepted))
            await refused.ShouldBeErrorAsync(HttpStatusCode.Conflict, "update.busy");
        Assert.Single(Directory.GetFiles(_app.UpdateDir.Path, "*.json"), f => Path.GetFileName(f) == UpdateProtocol.RequestFileName);
        Assert.Empty(Directory.GetFiles(_app.UpdateDir.Path, "*.tmp"));
    }
}
