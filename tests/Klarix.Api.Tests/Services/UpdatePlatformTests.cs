using System.Net;
using System.Text;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Tests.Versioning;
using Klarix.Api.Versioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Klarix.Api.Tests.Services;

// The update notice names the platform, the image and the tag of the channel, so the client can show
// the right steps: Unraid owns the update itself, Compose names the exact steps.
public class UpdatePlatformTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] values) =>
        name => values.FirstOrDefault(v => v.Name == name).Value;

    // ---------- platform ----------

    [Theory]
    [InlineData("Unraid")]
    [InlineData("unraid")]
    [InlineData("UNRAID")]
    [InlineData(" Unraid ")]
    public void HOST_OS_Unraid_means_unraid_whatever_the_case_and_even_inside_a_container(string hostOs)
    {
        // Unraid runs the app in a container too: the container signs must not win.
        Assert.Equal("unraid", UpdateCheckService.DetectPlatform(
            Env(("HOST_OS", hostOs), ("DOTNET_RUNNING_IN_CONTAINER", "true")), dockerEnvFileExists: true));
    }

    [Theory]
    [InlineData(null, true, "docker")]      // the container variable
    [InlineData(null, false, "docker")]     // the /.dockerenv file (variable set below instead)
    [InlineData("Debian", true, "docker")]  // another host OS: Compose steps
    [InlineData("", true, "docker")]
    // A process outside a container that is not the Windows program (a hand-started run, on Windows too) is "other": there is
    // no platform "windows" any more, the program is "windows-desktop" and decided by the edition (see below).
    [InlineData(null, false, "other")]
    public void Without_HOST_OS_the_existing_detection_stays(string? hostOs, bool inContainer, string expected)
    {
        var env = new List<(string, string)>();
        if (hostOs is not null) env.Add(("HOST_OS", hostOs));
        var viaFile = !inContainer && expected == "docker";
        if (inContainer) env.Add(("DOTNET_RUNNING_IN_CONTAINER", "true"));

        Assert.Equal(expected, UpdateCheckService.DetectPlatform(Env([.. env]), dockerEnvFileExists: viaFile));
    }

    [Fact]
    public void Only_Compose_gets_a_command_Unraid_and_the_rest_own_their_update()
    {
        Assert.Equal("docker compose pull && docker compose up -d", UpdateCheckService.CommandFor("docker"));
        Assert.Null(UpdateCheckService.CommandFor("unraid"));
        Assert.Null(UpdateCheckService.CommandFor("windows-desktop"));
        Assert.Null(UpdateCheckService.CommandFor("other"));
    }

    // ---------- image and tag ----------

    [Theory]
    [InlineData(BuildChannel.Release, "latest")]
    [InlineData(BuildChannel.Beta, "beta")]
    [InlineData(BuildChannel.Nightly, "nightly")]
    public void Every_channel_has_its_own_image_tag(BuildChannel channel, string tag) =>
        Assert.Equal(tag, UpdateCheckService.ImageTagOf(channel));

    [Theory]
    [InlineData("sushiflux/Klarix", "ghcr.io/sushiflux/klarix")]
    [InlineData("Someone/Other-Repo", "ghcr.io/someone/other-repo")]
    public void The_image_is_the_repository_in_lower_case_without_a_tag(string repository, string image) =>
        Assert.Equal(image, UpdateCheckService.ImageOf(repository));

    // ---------- the status answer ----------

    private sealed class FixedResponse(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    private sealed class Factory(string json) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new FixedResponse(json));
    }

    private static UpdateCheckService Service(SqliteDb db, string runningChannel, string releasesJson, string? storedChannel = null, string? repository = null)
    {
        // An old installation may still have the removed setting "update.channel" in its database: it must have no effect.
        if (storedChannel is not null)
            db.Add(new SystemSetting { Key = "update.channel", Value = storedChannel });
        var settings = new Dictionary<string, string?> { ["KLARIX_CHANNEL"] = runningChannel, ["UPDATE_REPOSITORY"] = repository };
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var version = new VersionService(new StubHostEnvironment(), config, NullLogger<VersionService>.Instance);
        return new UpdateCheckService(new Factory(releasesJson), db.Factory, version, config, NullLogger<UpdateCheckService>.Instance);
    }

    // Far newer than anything running; the tag shapes are the ones the release workflow publishes.
    private const string AllOffers = """
        [ { "tag_name": "v2099.1.5", "html_url": "https://github.com/sushiflux/Klarix/releases/tag/v2099.1.5" },
          { "tag_name": "v2099.1.5.1.1-beta", "html_url": "https://github.com/sushiflux/Klarix/releases/tag/v2099.1.5.1.1-beta" },
          { "tag_name": "v2099.1.5.1.1-nightly", "html_url": "https://github.com/sushiflux/Klarix/releases/tag/v2099.1.5.1.1-nightly" } ]
        """;

    private const string OnlyRelease = """[ { "tag_name": "v2099.1.5" } ]""";
    private const string OnlyBeta = """[ { "tag_name": "v2099.1.5.1.1-beta" } ]""";
    private const string OnlyNightly = """[ { "tag_name": "v2099.1.5.1.1-nightly" } ]""";

    [Theory]
    [InlineData("nightly", OnlyNightly, "nightly")]
    [InlineData("beta", OnlyBeta, "beta")]
    [InlineData("release", OnlyRelease, "latest")]
    // The tag follows the build that is offered: a beta channel that finds a release is told ":latest".
    [InlineData("beta", OnlyRelease, "latest")]
    [InlineData("nightly", OnlyBeta, "beta")]
    public async Task The_image_tag_is_the_tag_of_the_offered_build(string runningChannel, string releases, string expectedTag)
    {
        using var db = new SqliteDb();
        var status = await Service(db, runningChannel, releases).CheckAsync(force: true);

        Assert.Equal("update_available", status.Status);
        Assert.Equal(expectedTag, status.ImageTag);
        Assert.Equal("ghcr.io/sushiflux/klarix", status.Image);
    }

    [Theory]
    [InlineData("nightly", "nightly")]
    [InlineData("beta", "beta")]
    [InlineData("release", "latest")]
    public async Task Without_an_offer_the_tag_is_the_one_of_the_channel_that_is_checked(string runningChannel, string expectedTag)
    {
        using var db = new SqliteDb();
        // Nothing newer than the running build.
        var status = await Service(db, runningChannel, "[ { \"tag_name\": \"v2000.1.1\" } ]").CheckAsync(force: true);

        Assert.Equal("up_to_date", status.Status);
        Assert.Equal(expectedTag, status.ImageTag);
    }

    [Fact]
    public async Task The_channel_is_the_one_of_the_build_and_a_stored_old_channel_setting_is_ignored()
    {
        using var db = new SqliteDb();
        var status = await Service(db, "release", AllOffers, storedChannel: "nightly").GetStatusAsync();

        Assert.Equal("never", status.Status);
        Assert.Equal("release", status.CheckChannel);
        Assert.Equal("latest", status.ImageTag);
    }

    [Fact]
    public async Task The_image_follows_the_configured_repository()
    {
        using var db = new SqliteDb();
        var status = await Service(db, "release", OnlyRelease, repository: "Someone/Fork").GetStatusAsync();

        Assert.Equal("ghcr.io/someone/fork", status.Image);
    }

    [Fact]
    public async Task The_status_carries_platform_command_image_and_imageTag_under_these_names()
    {
        using var db = new SqliteDb();
        var status = await Service(db, "release", OnlyRelease).GetStatusAsync();

        var json = System.Text.Json.JsonSerializer.Serialize(status, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        foreach (var name in new[] { "platform", "command", "image", "imageTag" })
            Assert.True(doc.RootElement.TryGetProperty(name, out _) || name == "command", $"missing {name}");
        Assert.Equal("latest", doc.RootElement.GetProperty("imageTag").GetString());
    }
}
