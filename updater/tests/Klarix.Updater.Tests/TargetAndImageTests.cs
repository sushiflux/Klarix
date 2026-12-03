using Klarix.Api.Versioning;
using Klarix.Updater.Docker;
using Klarix.Updater.Release;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;

namespace Klarix.Updater.Tests;

// Target selection (only a newer version of the installation's channel that the updater found itself,
// and only the newest one) and the checks on a pulled image.
public sealed class TargetSelectionTests
{
    private static List<ReleaseOffer> Offers(params string[] tags) =>
        tags.Select(t => { Assert.True(ReleaseOffers.TryParseTag(t, out var o)); return o; }).ToList();

    private static VersionId V(string v) { Assert.True(ReleaseOffers.TryParseVersion(v, out var id)); return id; }

    private static ReleaseOffer Select(List<ReleaseOffer> offers, string target, BuildChannel targetChannel, BuildChannel install,
        string running, BuildChannel runningChannel) =>
        TargetSelection.Select(offers, target, targetChannel, install, V(running), runningChannel, running);

    [Fact]
    public void Newest_of_the_channel_is_accepted()
    {
        var offers = Offers("v2026.12.12.0.88-nightly", "v2026.12.1.0.1-nightly", "v2026.11.9");
        var o = Select(offers, "v2026.12.12.0.88", BuildChannel.Nightly, BuildChannel.Nightly, "v2026.12.1.0.1", BuildChannel.Nightly);
        Assert.Equal("v2026.12.12.0.88-nightly", o.Tag);
    }

    [Fact]
    public void Target_missing_from_the_list_is_not_offered()
    {
        var e = Assert.Throws<StepFailure>(() => Select(Offers("v2026.12.1.0.1-nightly"), "v2026.12.12.0.88", BuildChannel.Nightly,
            BuildChannel.Nightly, "v2026.12.1.0.1", BuildChannel.Nightly));
        Assert.Equal(Codes.TargetNotOffered, e.Code);
    }

    [Fact]
    public void Same_version_with_another_channel_suffix_is_not_the_target()
    {
        // A beta tag of the requested five-segment id does not stand in for the nightly one.
        var e = Assert.Throws<StepFailure>(() => Select(Offers("v2026.12.12.0.88-beta"), "v2026.12.12.0.88", BuildChannel.Nightly,
            BuildChannel.Nightly, "v2026.12.1.0.1", BuildChannel.Nightly));
        Assert.Equal(Codes.TargetNotOffered, e.Code);
    }

    [Fact]
    public void Newer_offer_makes_the_target_outdated()
    {
        var e = Assert.Throws<StepFailure>(() => Select(Offers("v2026.12.12.0.88-nightly", "v2026.12.13.0.89-nightly"), "v2026.12.12.0.88",
            BuildChannel.Nightly, BuildChannel.Nightly, "v2026.12.1.0.1", BuildChannel.Nightly));
        Assert.Equal(Codes.TargetOutdated, e.Code);
        Assert.Equal(["v2026.12.12.0.88", "v2026.12.13.0.89"], e.Params);
    }

    [Theory]
    [InlineData("v2026.12.1.0.1")]   // the running version itself
    [InlineData("v2025.12.40.0.4")]  // older year; within a year the commit counter decides, the month is not compared
    public void Never_a_downgrade(string target)
    {
        var e = Assert.Throws<StepFailure>(() => Select(Offers(target + "-nightly"), target, BuildChannel.Nightly, BuildChannel.Nightly,
            "v2026.12.1.0.1", BuildChannel.Nightly));
        Assert.Equal(Codes.Downgrade, e.Code);
        Assert.Equal([target, "v2026.12.1.0.1"], e.Params);
    }

    [Fact]
    public void Release_of_the_same_commit_beats_a_running_beta_but_a_nightly_does_not()
    {
        var offers = Offers("v2026.12.12", "v2026.12.12.3.40-nightly");
        Assert.Equal("v2026.12.12", Select(offers, "v2026.12.12", BuildChannel.Release, BuildChannel.Beta, "v2026.12.12.2.10", BuildChannel.Beta).Tag);
        var e = Assert.Throws<StepFailure>(() => Select(Offers("v2026.12.12.3.40-nightly"), "v2026.12.12.3.40", BuildChannel.Nightly,
            BuildChannel.Nightly, "v2026.12.12.2.10", BuildChannel.Beta));
        Assert.Equal(Codes.Downgrade, e.Code);
    }

    [Theory]
    [InlineData(BuildChannel.Nightly, BuildChannel.Release, true)]
    [InlineData(BuildChannel.Beta, BuildChannel.Release, true)]
    [InlineData(BuildChannel.Nightly, BuildChannel.Beta, true)]
    [InlineData(BuildChannel.Release, BuildChannel.Beta, false)]
    [InlineData(BuildChannel.Release, BuildChannel.Nightly, false)]
    [InlineData(BuildChannel.Beta, BuildChannel.Nightly, false)]
    public void Channel_of_the_installation_limits_the_target(BuildChannel target, BuildChannel install, bool refused)
    {
        if (refused)
        {
            var e = Assert.Throws<StepFailure>(() => TargetSelection.CheckChannel(target, install));
            Assert.Equal(Codes.ChannelMismatch, e.Code);
            Assert.Equal([ReleaseOffers.ChannelNameOf(target), ReleaseOffers.ChannelNameOf(install)], e.Params);
        }
        else TargetSelection.CheckChannel(target, install);
    }

    [Fact]
    public async Task Channel_mismatch_is_refused_in_the_preflight()
    {
        var s = new Scenario();
        s.Docker.Tags[Scenario.Repo + ":latest"] = Scenario.OldImage;
        var app = s.Docker.App();
        s.Docker.Containers[app.Id] = new FakeDocker.Container
        {
            Id = app.Id, Project = app.Project, Service = app.Service, ConfigImage = Scenario.Repo + ":latest",
            ImageId = app.ImageId, Labels = app.Labels, Mounts = app.Mounts, Env = app.Env,
        };
        var status = await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Equal(UpdateProtocol.RunStates.Refused, status.State);
        Assert.Equal(Codes.ChannelMismatch, s.PublicStatus()!.Error!.Code);
        Assert.Equal(["nightly", "release"], s.PublicStatus()!.Error!.Params);
    }

    [Fact]
    public void Release_list_parsing_skips_drafts_and_foreign_tags()
    {
        var json = """
            [ { "tag_name": "v2026.12.12.0.88-nightly", "draft": false },
              { "tag_name": "v2026.12.13.0.90-nightly", "draft": true },
              { "tag_name": "v2026.12.14-rc1", "draft": false },
              { "tag_name": "v2026.12.14.0.1", "draft": false },
              { "tag_name": "v2026.12.9", "draft": false },
              "junk" ]
            """;
        var offers = ReleaseSource.Parse(System.Text.Encoding.UTF8.GetBytes(json));
        Assert.Equal(["v2026.12.12.0.88-nightly", "v2026.12.9"], offers.Select(o => o.Tag));
        Assert.Equal(Codes.SourceFailed, Assert.Throws<StepFailure>(() => ReleaseSource.Parse("{}"u8.ToArray())).Code);
        Assert.Equal(["not_json"], Assert.Throws<StepFailure>(() => ReleaseSource.Parse("<html>"u8.ToArray())).Params);
    }

    // The app (UpdateCheckService) offers only releases that carry the server marker asset; the updater compiles the same
    // ReleaseOffers file and must apply the same rule, or a desktop-only release newest in the list refuses every one-click update.
    [Fact]
    public void Release_list_parsing_skips_releases_without_the_server_assets_like_the_app()
    {
        Assert.Equal("klarix-compose.yaml", ReleaseOffers.ServerMarkerAsset);
        var json = """
            [ { "tag_name": "v2026.12.14.0.1", "draft": false, "assets": [ { "name": "Klarix-Setup-v2026.12.14.exe" }, { "name": "releases.release.json" } ] },
              { "tag_name": "v2026.12.12.0.88-nightly", "draft": false, "assets": [ { "name": "klarix-compose.yaml" } ] },
              { "tag_name": "v2026.12.9", "draft": false } ]
            """;
        var offers = ReleaseSource.Parse(System.Text.Encoding.UTF8.GetBytes(json));
        Assert.Equal(["v2026.12.12.0.88-nightly", "v2026.12.9"], offers.Select(o => o.Tag));
    }

    [Fact]
    public void A_desktop_only_release_newest_in_the_list_does_not_make_the_server_target_outdated()
    {
        var json = """
            [ { "tag_name": "v2026.12.14.0.1", "draft": false, "assets": [ { "name": "releases.release.json" } ] },
              { "tag_name": "v2026.12.12.0.88-nightly", "draft": false, "assets": [ { "name": "klarix-compose.yaml" } ] } ]
            """;
        var offers = ReleaseSource.Parse(System.Text.Encoding.UTF8.GetBytes(json));
        Assert.Equal("v2026.12.12.0.88-nightly", ReleaseOffers.Best(offers, BuildChannel.Nightly)!.Tag);
    }

    [Fact]
    public async Task Release_source_sends_the_generic_request_and_caps_the_size()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new ByteArrayContent(new byte[ReleaseSource.MaxResponseBytes + 10]) });
        var source = new ReleaseSource(handler, "https://api.github.com", "sushiflux/Klarix");
        var e = await Assert.ThrowsAsync<StepFailure>(() => source.FetchAsync());
        Assert.Equal(["too_large"], e.Params);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal("https://api.github.com/repos/sushiflux/Klarix/releases?per_page=30", sent.RequestUri!.ToString());
        Assert.Equal("Klarix-Updater", sent.Headers.UserAgent.ToString());

        var notFound = new ReleaseSource(new StubHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)), "https://api.github.com", "sushiflux/Klarix");
        Assert.Equal(["http_404"], (await Assert.ThrowsAsync<StepFailure>(() => notFound.FetchAsync())).Params);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }
}

public sealed class ImageCheckTests
{
    private const string Repo = Scenario.Repo;

    [Fact]
    public void Valid_image_gives_its_digest() =>
        Assert.Equal(Scenario.NewDigest, ImageChecks.Verify(Scenario.Image(Scenario.NewImage, Scenario.NewVersion, Scenario.NewDigest),
            Repo, Scenario.NewVersion, Scenario.Source, Scenario.OldImage));

    [Fact]
    public void Source_label_comparison_ignores_case_and_trailing_slash() =>
        ImageChecks.Verify(Scenario.Image(Scenario.NewImage, Scenario.NewVersion, Scenario.NewDigest, "https://github.com/SushiFlux/klarix/"),
            Repo, Scenario.NewVersion, Scenario.Source, Scenario.OldImage);

    [Theory]
    [InlineData("version")]
    [InlineData("source")]
    [InlineData("digest")]
    [InlineData("foreign_digest")]
    [InlineData("same")]
    public void Unverified_images_are_refused(string what)
    {
        var image = what switch
        {
            "version" => Scenario.Image(Scenario.NewImage, "v2026.12.12.0.87", Scenario.NewDigest),
            "source" => Scenario.Image(Scenario.NewImage, Scenario.NewVersion, Scenario.NewDigest, "https://github.com/sushiflux/Klarix-fork"),
            "digest" => Scenario.Image(Scenario.NewImage, Scenario.NewVersion, null),
            "foreign_digest" => Scenario.Image(Scenario.NewImage, Scenario.NewVersion, null) with { RepoDigests = ["docker.io/someone/klarix@" + Scenario.NewDigest] },
            _ => Scenario.Image(Scenario.OldImage, Scenario.NewVersion, Scenario.NewDigest),
        };
        var e = Assert.Throws<StepFailure>(() => ImageChecks.Verify(image, Repo, Scenario.NewVersion, Scenario.Source, Scenario.OldImage));
        Assert.Equal(Codes.ImageUnverified, e.Code);
    }
}
