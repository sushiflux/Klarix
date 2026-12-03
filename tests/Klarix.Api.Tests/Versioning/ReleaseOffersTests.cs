using Klarix.Api.Services;
using Klarix.Api.Versioning;

namespace Klarix.Api.Tests.Versioning;

// The pure rules about published builds: which tags are ours, which channel they belong to, which offer a
// channel sees as the newest, and that nothing is ever offered as an update when it is not newer. All
// versions here are invented.
public class ReleaseOffersTests
{
    private static ReleaseOffer Offer(string tag)
    {
        Assert.True(ReleaseOffers.TryParseTag(tag, out var offer), $"{tag} should be one of our tags");
        return offer;
    }

    private static VersionId Id(string version)
    {
        Assert.True(VersionId.TryParse(version, out var id));
        return id;
    }

    // ── tags ──────────────────────────────────────────────────

    [Theory]
    [InlineData("v2026.12.3", "v2026.12.3", BuildChannel.Release, 2026, 12, 3, 0, 0)]
    [InlineData("v2027.1.120", "v2027.1.120", BuildChannel.Release, 2027, 1, 120, 0, 0)]
    [InlineData("v2026.12.12.0.88-nightly", "v2026.12.12.0.88", BuildChannel.Nightly, 2026, 12, 12, 0, 88)]
    [InlineData("v2026.12.12.7.5067-beta", "v2026.12.12.7.5067", BuildChannel.Beta, 2026, 12, 12, 7, 5067)]
    [InlineData("v2026.10.0.0.0-nightly", "v2026.10.0.0.0", BuildChannel.Nightly, 2026, 10, 0, 0, 0)]
    [InlineData("v2026.12.999999999.999999999.999999999-beta", "v2026.12.999999999.999999999.999999999", BuildChannel.Beta, 2026, 12, 999999999, 999999999, 999999999)]
    public void TryParseTag_reads_the_tags_of_our_scheme(string tag, string version, BuildChannel channel, int year, int month, int commit, int prompts, int lines)
    {
        Assert.True(ReleaseOffers.TryParseTag(tag, out var offer));
        Assert.Equal(tag, offer.Tag);
        Assert.Equal(version, offer.Version);
        Assert.Equal(channel, offer.Channel);
        Assert.Equal(new VersionId(year, month, commit, prompts, lines), offer.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("nightly")]
    [InlineData("v2026.12.3-nightly")]                  // a release's three segments with a pre-release suffix
    [InlineData("v2026.12.3-beta")]
    [InlineData("v2026.12.12.0.88")]                    // five segments without a suffix are no release
    [InlineData("v2026.12.12.0.88-rc1")]                // old rc tags are history
    [InlineData("v2026.12.12.0.88-NIGHTLY")]            // exact, case-sensitive
    [InlineData("v2026.12.12.0.88-nightly-beta")]
    [InlineData("V2026.12.3")]
    [InlineData("2026.12.3")]                           // the tag has the "v"
    [InlineData("v2026.12.3.1")]                        // four segments: the scheme before version.txt, never a tag
    [InlineData("v2026.12.3.1.2.3")]
    [InlineData("v2026.13.1")]                          // month out of range
    [InlineData("v2026.0.1")]
    [InlineData("v2026.00.1")]
    [InlineData("v2026.012.1")]
    [InlineData("v1999.12.3")]                          // year before 2000
    [InlineData("v26.12.3")]
    [InlineData("v2026.12.03")]                         // no leading zeros: one canonical text per version
    [InlineData("v2026.12.12.00.88-nightly")]
    [InlineData("v2026.12.1234567890")]                 // ten digits do not fit an int
    [InlineData("v2026.12.-3")]
    [InlineData("v2026.12.3 ")]
    [InlineData(" v2026.12.3")]
    [InlineData("v2026.12.3\n")]                        // "$" would let this through, \z does not
    [InlineData("v2026.12.3\n-nightly")]
    [InlineData("v2026.12.3/../x")]
    [InlineData("v2026.12.3;rm -rf /")]
    [InlineData("v2026.12.3$(id)")]
    [InlineData("v2026.12.3`id`")]
    [InlineData("v2026.12.3|x")]
    [InlineData("v２０２６.12.3")]                      // full-width digits: \d would match them, [0-9] does not
    [InlineData("v2026.12.٣")]                          // Arabic-Indic digit three
    public void TryParseTag_turns_away_everything_that_is_not_our_scheme(string? tag)
    {
        Assert.False(ReleaseOffers.TryParseTag(tag, out var offer));
        Assert.Null(offer);
    }

    [Fact]
    public void A_release_tag_has_three_segments_and_a_beta_or_nightly_tag_five()
    {
        Assert.Equal(BuildChannel.Release, Offer("v2026.12.3").Channel);
        Assert.Equal(BuildChannel.Beta, Offer("v2026.12.3.1.1-beta").Channel);
        Assert.Equal(BuildChannel.Nightly, Offer("v2026.12.3.1.1-nightly").Channel);
        Assert.False(ReleaseOffers.TryParseTag("v2026.12.3-beta", out _));
        Assert.False(ReleaseOffers.TryParseTag("v2026.12.3.1.1", out _));
    }

    // ── version strings (what the update protocol carries) ────

    [Theory]
    [InlineData("v2026.12.3", null, true)]
    [InlineData("v2026.12.12.0.88", null, true)]
    [InlineData("v2026.12.3", BuildChannel.Release, true)]
    [InlineData("v2026.12.3", BuildChannel.Beta, false)]
    [InlineData("v2026.12.3", BuildChannel.Nightly, false)]
    [InlineData("v2026.12.12.0.88", BuildChannel.Release, false)]
    [InlineData("v2026.12.12.0.88", BuildChannel.Beta, true)]
    [InlineData("v2026.12.12.0.88", BuildChannel.Nightly, true)]
    [InlineData("v2026.12.12.0.88", BuildChannel.Dev, false)]
    [InlineData("v2026.12.12.0.88-nightly", null, false)]      // the tag suffix is not part of a version
    [InlineData("2026.12.12.0.88", null, false)]
    [InlineData("v2026.12.3 ", null, false)]
    [InlineData("v2026.12.3\n", null, false)]
    [InlineData("v2026.12.3/../x", null, false)]
    [InlineData("v2026.12.3;id", null, false)]
    [InlineData("v2026.12.3.1", null, false)]
    [InlineData("", null, false)]
    [InlineData(null, null, false)]
    public void IsVersionString_accepts_only_the_canonical_text_and_checks_the_shape_of_the_channel(string? version, BuildChannel? channel, bool expected)
    {
        Assert.Equal(expected, ReleaseOffers.IsVersionString(version, channel));
        if (channel is null) Assert.Equal(expected, ReleaseOffers.TryParseVersion(version, out _));
    }

    [Fact]
    public void TryParseVersion_returns_the_parsed_id()
    {
        Assert.True(ReleaseOffers.TryParseVersion("v2026.12.12.7.88", out var id));
        Assert.Equal(new VersionId(2026, 12, 12, 7, 88), id);
        Assert.False(ReleaseOffers.TryParseVersion("v2026.12.12.7.88-beta", out _));
    }

    // ── channels ↔ names, tags and image tags ─────────────────

    [Theory]
    [InlineData(BuildChannel.Release, "release", "", "latest")]
    [InlineData(BuildChannel.Beta, "beta", "-beta", "beta")]
    [InlineData(BuildChannel.Nightly, "nightly", "-nightly", "nightly")]
    public void A_channel_has_one_name_one_tag_suffix_and_one_image_tag(BuildChannel channel, string name, string suffix, string imageTag)
    {
        Assert.Equal(name, ReleaseOffers.ChannelNameOf(channel));
        Assert.Equal(suffix, ReleaseOffers.TagSuffixOf(channel));
        Assert.Equal(imageTag, ReleaseOffers.ImageTagOf(channel));

        Assert.True(ReleaseOffers.TryParseChannelName(name, out var parsed));
        Assert.Equal(channel, parsed);
        Assert.True(ReleaseOffers.TryChannelOfImageTag(imageTag, out var fromImageTag));
        Assert.Equal(channel, fromImageTag);
    }

    [Fact]
    public void Dev_has_a_name_but_is_no_published_channel()
    {
        Assert.Equal("dev", ReleaseOffers.ChannelNameOf(BuildChannel.Dev));
        Assert.Equal("", ReleaseOffers.TagSuffixOf(BuildChannel.Dev));
        Assert.Equal("latest", ReleaseOffers.ImageTagOf(BuildChannel.Dev));
        Assert.False(ReleaseOffers.TryParseChannelName("dev", out _));
        Assert.Null(ReleaseOffers.TagOf("v2026.12.3", BuildChannel.Dev));
    }

    [Theory]
    [InlineData("Release")]
    [InlineData("NIGHTLY")]
    [InlineData(" beta")]
    [InlineData("beta ")]
    [InlineData("latest")]
    [InlineData("stable")]
    [InlineData("")]
    [InlineData(null)]
    public void Channel_names_are_read_exactly(string? name)
    {
        Assert.False(ReleaseOffers.TryParseChannelName(name, out _));
    }

    [Theory]
    [InlineData("2026.12.12.0.88")]       // a fixed version tag is no channel (the updater refuses such an installation)
    [InlineData("release")]
    [InlineData("Latest")]
    [InlineData("latest ")]
    [InlineData("")]
    [InlineData(null)]
    public void Only_latest_beta_and_nightly_are_channel_tags(string? tag)
    {
        Assert.False(ReleaseOffers.TryChannelOfImageTag(tag, out _));
    }

    [Theory]
    [InlineData("v2026.12.3", BuildChannel.Release, "v2026.12.3")]
    [InlineData("v2026.12.12.0.88", BuildChannel.Nightly, "v2026.12.12.0.88-nightly")]
    [InlineData("v2026.12.12.0.88", BuildChannel.Beta, "v2026.12.12.0.88-beta")]
    [InlineData("v2026.12.12.0.88", BuildChannel.Release, null)]    // wrong shape for the channel
    [InlineData("v2026.12.3", BuildChannel.Nightly, null)]
    [InlineData("v2026.12.3;id", BuildChannel.Release, null)]
    public void TagOf_joins_a_version_and_a_channel_and_refuses_a_wrong_shape(string version, BuildChannel channel, string? expected)
    {
        Assert.Equal(expected, ReleaseOffers.TagOf(version, channel));
        if (expected is not null)
        {
            // and the tag reads back as the same version in the same channel
            var offer = Offer(expected);
            Assert.Equal(version, offer.Version);
            Assert.Equal(channel, offer.Channel);
        }
    }

    [Fact]
    public void A_dev_build_follows_releases_and_every_other_build_its_own_channel()
    {
        Assert.Equal(BuildChannel.Release, ReleaseOffers.OfferChannelOf(BuildChannel.Dev));
        Assert.Equal(BuildChannel.Release, ReleaseOffers.OfferChannelOf(BuildChannel.Release));
        Assert.Equal(BuildChannel.Beta, ReleaseOffers.OfferChannelOf(BuildChannel.Beta));
        Assert.Equal(BuildChannel.Nightly, ReleaseOffers.OfferChannelOf(BuildChannel.Nightly));
    }

    // ── order: IsNewer ────────────────────────────────────────

    [Theory]
    // same channel: the counters decide
    [InlineData("v2026.12.12.0.89", BuildChannel.Nightly, "v2026.12.12.0.88", BuildChannel.Nightly, true)]
    [InlineData("v2026.12.12.1.0", BuildChannel.Nightly, "v2026.12.12.0.999", BuildChannel.Nightly, true)]
    [InlineData("v2026.12.13.0.0", BuildChannel.Nightly, "v2026.12.12.9.9999", BuildChannel.Nightly, true)]
    [InlineData("v2026.12.12.0.88", BuildChannel.Nightly, "v2026.12.12.0.88", BuildChannel.Nightly, false)]    // equal is not newer
    [InlineData("v2026.12.12.0.87", BuildChannel.Nightly, "v2026.12.12.0.88", BuildChannel.Nightly, false)]    // older: a downgrade
    [InlineData("v2026.12.11.9.9999", BuildChannel.Nightly, "v2026.12.12.0.1", BuildChannel.Nightly, false)]
    // the same commit: a release outranks a beta outranks a nightly
    [InlineData("v2026.12.12", BuildChannel.Release, "v2026.12.12.5.500", BuildChannel.Nightly, true)]
    [InlineData("v2026.12.12", BuildChannel.Release, "v2026.12.12.5.500", BuildChannel.Beta, true)]
    [InlineData("v2026.12.12.5.500", BuildChannel.Beta, "v2026.12.12.5.500", BuildChannel.Nightly, true)]
    [InlineData("v2026.12.12.5.500", BuildChannel.Nightly, "v2026.12.12", BuildChannel.Release, false)]        // never down to a nightly of the same commit
    [InlineData("v2026.12.12.5.500", BuildChannel.Beta, "v2026.12.12", BuildChannel.Release, false)]
    [InlineData("v2026.12.12.5.500", BuildChannel.Nightly, "v2026.12.12.5.500", BuildChannel.Beta, false)]
    // a newer commit wins whatever its channel
    [InlineData("v2026.12.13.0.1", BuildChannel.Nightly, "v2026.12.12", BuildChannel.Release, true)]
    [InlineData("v2027.1.1", BuildChannel.Release, "v2026.12.999", BuildChannel.Release, true)]
    [InlineData("v2026.12.999", BuildChannel.Release, "v2027.1.1", BuildChannel.Release, false)]
    // a release is compared by three segments only: the counters of the running id do not matter
    [InlineData("v2026.12.12", BuildChannel.Release, "v2026.12.12.9.9999", BuildChannel.Release, false)]
    [InlineData("v2026.12.13", BuildChannel.Release, "v2026.12.12.9.9999", BuildChannel.Release, true)]
    public void IsNewer_follows_the_channel_aware_order_and_is_never_true_for_equal_or_older(
        string candidate, BuildChannel candidateChannel, string running, BuildChannel runningChannel, bool expected)
    {
        Assert.Equal(expected, ReleaseOffers.IsNewer(Id(candidate), candidateChannel, Id(running), runningChannel));
    }

    [Fact]
    public void IsNewer_never_says_yes_in_both_directions()
    {
        string[] versions = ["v2026.12.11", "v2026.12.12", "v2026.12.12.1.5", "v2026.12.12.2.5", "v2026.12.13.0.1"];
        BuildChannel[] channels = [BuildChannel.Nightly, BuildChannel.Beta, BuildChannel.Release];
        foreach (var a in versions) foreach (var ca in channels)
        foreach (var b in versions) foreach (var cb in channels)
        {
            var ab = ReleaseOffers.IsNewer(Id(a), ca, Id(b), cb);
            var ba = ReleaseOffers.IsNewer(Id(b), cb, Id(a), ca);
            Assert.False(ab && ba, $"{a} {ca} and {b} {cb} are each newer than the other");
        }
    }

    // ── order: Best and BestUpdate ────────────────────────────

    private static List<ReleaseOffer> Feed() =>
    [
        Offer("v2026.12.10"),
        Offer("v2026.12.11.3.40-beta"),
        Offer("v2026.12.12.5.500-nightly"),
        Offer("v2026.12.9.1.1-nightly"),
        Offer("v2026.12.8"),
    ];

    [Theory]
    [InlineData(BuildChannel.Release, "v2026.12.10")]                // a release channel sees only releases
    [InlineData(BuildChannel.Beta, "v2026.12.11.3.40-beta")]         // beta sees releases and betas
    [InlineData(BuildChannel.Nightly, "v2026.12.12.5.500-nightly")]  // nightly sees everything
    [InlineData(BuildChannel.Dev, "v2026.12.10")]                    // a dev build follows releases
    public void Best_is_the_newest_offer_the_channel_sees(BuildChannel offered, string expectedTag)
    {
        Assert.Equal(expectedTag, ReleaseOffers.Best(Feed(), offered)!.Tag);
    }

    [Fact]
    public void Best_does_not_depend_on_the_order_of_the_list()
    {
        var feed = Feed();
        var expected = ReleaseOffers.Best(feed, BuildChannel.Nightly)!.Tag;
        for (var i = 0; i < feed.Count; i++)
        {
            var rotated = feed.Skip(i).Concat(feed.Take(i)).ToList();
            Assert.Equal(expected, ReleaseOffers.Best(rotated, BuildChannel.Nightly)!.Tag);
            rotated.Reverse();
            Assert.Equal(expected, ReleaseOffers.Best(rotated, BuildChannel.Nightly)!.Tag);
        }
    }

    [Fact]
    public void On_the_same_commit_a_release_beats_a_beta_beats_a_nightly()
    {
        var feed = new List<ReleaseOffer>
        {
            Offer("v2026.12.20.9.900-nightly"), Offer("v2026.12.20.8.800-beta"), Offer("v2026.12.20"),
        };
        Assert.Equal("v2026.12.20", ReleaseOffers.Best(feed, BuildChannel.Nightly)!.Tag);
        Assert.Equal("v2026.12.20", ReleaseOffers.Best(feed, BuildChannel.Beta)!.Tag);

        feed.RemoveAt(2);
        Assert.Equal("v2026.12.20.8.800-beta", ReleaseOffers.Best(feed, BuildChannel.Nightly)!.Tag);
    }

    [Fact]
    public void Best_of_a_list_without_a_visible_offer_is_null()
    {
        Assert.Null(ReleaseOffers.Best([], BuildChannel.Nightly));
        Assert.Null(ReleaseOffers.Best([Offer("v2026.12.12.5.500-nightly"), Offer("v2026.12.11.3.40-beta")], BuildChannel.Release));
    }

    [Fact]
    public void On_equal_order_the_first_offer_wins()
    {
        var first = Offer("v2026.12.12.5.500-nightly");
        var second = first with { Tag = "v2026.12.12.5.500-nightly" };
        Assert.Same(first, ReleaseOffers.Best([first, second], BuildChannel.Nightly));
    }

    [Fact]
    public void BestUpdate_offers_only_what_is_newer_than_the_running_build()
    {
        var feed = Feed();
        // running an older nightly: the newest nightly is an update
        Assert.Equal("v2026.12.12.5.500-nightly",
            ReleaseOffers.BestUpdate(feed, BuildChannel.Nightly, Id("v2026.12.12.5.499"), BuildChannel.Nightly)!.Tag);
        // running exactly that build, or a newer one: nothing
        Assert.Null(ReleaseOffers.BestUpdate(feed, BuildChannel.Nightly, Id("v2026.12.12.5.500"), BuildChannel.Nightly));
        Assert.Null(ReleaseOffers.BestUpdate(feed, BuildChannel.Nightly, Id("v2026.12.12.6.1"), BuildChannel.Nightly));
        Assert.Null(ReleaseOffers.BestUpdate(feed, BuildChannel.Nightly, Id("v2026.12.14.0.1"), BuildChannel.Nightly));
    }

    [Fact]
    public void BestUpdate_never_downgrades_from_a_release_to_a_pre_release_of_the_same_commit()
    {
        var feed = new List<ReleaseOffer> { Offer("v2026.12.12.5.500-nightly"), Offer("v2026.12.12.4.100-beta") };
        // the running release is v2026.12.12; a nightly or beta of the same commit is below it
        Assert.Null(ReleaseOffers.BestUpdate(feed, BuildChannel.Nightly, Id("v2026.12.12"), BuildChannel.Release));
        Assert.Null(ReleaseOffers.BestUpdate(feed, BuildChannel.Beta, Id("v2026.12.12"), BuildChannel.Release));
    }

    [Fact]
    public void BestUpdate_lets_a_channel_receive_a_release_that_is_newer()
    {
        // a beta or nightly installation follows its channel tag, and a release run moves all channel tags
        var feed = new List<ReleaseOffer> { Offer("v2026.12.12.5.500-nightly"), Offer("v2026.12.13") };
        Assert.Equal("v2026.12.13", ReleaseOffers.BestUpdate(feed, BuildChannel.Nightly, Id("v2026.12.12.5.500"), BuildChannel.Nightly)!.Tag);
        Assert.Equal("v2026.12.13", ReleaseOffers.BestUpdate(feed, BuildChannel.Beta, Id("v2026.12.12.4.1"), BuildChannel.Beta)!.Tag);
    }

    [Fact]
    public void Skipped_versions_are_jumped_over_in_one_step()
    {
        var feed = new List<ReleaseOffer> { Offer("v2026.12.3"), Offer("v2026.12.4"), Offer("v2026.12.5"), Offer("v2026.12.6") };
        Assert.Equal("v2026.12.6", ReleaseOffers.BestUpdate(feed, BuildChannel.Release, Id("v2026.12.2"), BuildChannel.Release)!.Tag);
    }

    // ── repository and images ─────────────────────────────────

    [Theory]
    [InlineData("sushiflux/Klarix")]
    [InlineData("owner/name")]
    [InlineData("a.b-c_d/e.f-g_h")]
    [InlineData("o/.github")]
    public void A_repository_is_owner_slash_name(string repository)
    {
        Assert.True(ReleaseOffers.IsValidRepository(repository));
        Assert.Equal(repository, ReleaseOffers.ResolveRepository(repository));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("owner")]
    [InlineData("owner/")]
    [InlineData("/name")]
    [InlineData("a/b/c")]
    [InlineData("../x")]
    [InlineData("x/..")]
    [InlineData("./x")]
    [InlineData("../../etc")]
    [InlineData("a b/c")]
    [InlineData("a/b c")]
    [InlineData("a/b\n")]
    [InlineData("a/b?x=1")]
    [InlineData("a/b#frag")]
    [InlineData("a:b/c")]
    [InlineData("é/name")]
    public void Anything_else_falls_back_to_the_default_repository(string? repository)
    {
        Assert.False(ReleaseOffers.IsValidRepository(repository));
        Assert.Equal(ReleaseOffers.DefaultRepository, ReleaseOffers.ResolveRepository(repository));
    }

    [Fact]
    public void A_repository_name_is_limited_to_100_characters_per_part()
    {
        Assert.True(ReleaseOffers.IsValidRepository(new string('a', 100) + "/" + new string('b', 100)));
        Assert.False(ReleaseOffers.IsValidRepository(new string('a', 101) + "/b"));
        Assert.False(ReleaseOffers.IsValidRepository("a/" + new string('b', 101)));
    }

    [Fact]
    public void The_image_is_the_lower_case_registry_address_without_a_tag()
    {
        Assert.Equal("ghcr.io/sushiflux/klarix", ReleaseOffers.ImageOf("sushiflux/Klarix"));
        Assert.Equal("ghcr.io/owner/name", ReleaseOffers.ImageOf("Owner/NAME"));
    }

    [Theory]
    [InlineData("v2026.12.12.0.88", "2026.12.12.0.88")]
    [InlineData("v2026.12.3", "2026.12.3")]
    [InlineData("v2026.12.3-nightly", null)]
    [InlineData("2026.12.3", null)]
    [InlineData("latest", null)]
    [InlineData("v2026.12.3:latest", null)]
    [InlineData(null, null)]
    public void The_version_image_tag_is_the_version_without_its_v(string? version, string? expected)
    {
        Assert.Equal(expected, ReleaseOffers.VersionImageTagOf(version));
    }

    // ── the same answers as the update check service today ────

    // UpdateCheckService still has its own copies until it is switched over; these pin that nothing differs
    // for every value the service accepts, so the switch cannot change a visible result.
    [Theory]
    [InlineData(BuildChannel.Release)]
    [InlineData(BuildChannel.Beta)]
    [InlineData(BuildChannel.Nightly)]
    [InlineData(BuildChannel.Dev)]
    public void Image_tags_equal_those_of_the_update_check_service(BuildChannel channel)
    {
        Assert.Equal(UpdateCheckService.ImageTagOf(channel), ReleaseOffers.ImageTagOf(channel));
    }

    [Theory]
    [InlineData("sushiflux/Klarix")]
    [InlineData("Owner/NAME")]
    [InlineData("a.b/c_d")]
    public void Image_and_repository_equal_those_of_the_update_check_service(string repository)
    {
        Assert.Equal(UpdateCheckService.ImageOf(repository), ReleaseOffers.ImageOf(repository));
        Assert.Equal(UpdateCheckService.ResolveRepository(repository), ReleaseOffers.ResolveRepository(repository));
    }

    [Theory]
    [InlineData("v2026.11.14", "release")]
    [InlineData("v2026.11.12.13.557-beta", "beta")]
    [InlineData("v2026.11.12.13.557-nightly", "nightly")]
    public void Channels_of_real_looking_tags_equal_the_channel_names_of_the_version_service(string tag, string channelName)
    {
        var offer = Offer(tag);
        Assert.Equal(channelName, ReleaseOffers.ChannelNameOf(offer.Channel));
        Assert.Equal(VersionService.ChannelNameOf(offer.Channel), ReleaseOffers.ChannelNameOf(offer.Channel));
        Assert.Equal(VersionService.ParseChannel(channelName), offer.Channel);
    }
}

// Which edition a release is built for: the files on the release page decide.
public class ReleaseAssetTests
{
    [Fact]
    public void The_server_needs_the_compose_file_and_judges_a_list_that_has_no_assets_property_by_its_tag()
    {
        Assert.True(ReleaseOffers.CarriesServerAssets(["klarix-compose.yaml", "klarix.env.example"]));
        Assert.False(ReleaseOffers.CarriesServerAssets([]));
        Assert.False(ReleaseOffers.CarriesServerAssets(["Klarix-Setup-v2099.1.5.exe", "releases.release.json"]));
        Assert.False(ReleaseOffers.CarriesServerAssets(["KLARIX-COMPOSE.YAML"]));      // exact names
        Assert.True(ReleaseOffers.CarriesServerAssets(null));
    }

    [Theory]
    [InlineData(BuildChannel.Release, "releases.release.json", true)]
    [InlineData(BuildChannel.Nightly, "releases.nightly.json", true)]
    [InlineData(BuildChannel.Release, "releases.nightly.json", false)]
    [InlineData(BuildChannel.Nightly, "releases.release.json", false)]
    [InlineData(BuildChannel.Beta, "releases.beta.json", false)]
    [InlineData(BuildChannel.Dev, "releases.dev.json", false)]
    [InlineData(BuildChannel.Release, "Releases.release.json", false)]
    public void The_program_needs_the_feed_file_of_the_package_channel_of_the_tag(BuildChannel channel, string asset, bool carried)
    {
        Assert.Equal(carried, ReleaseOffers.CarriesDesktopAssets(["Klarix-Setup-x.exe", asset], channel));
    }

    [Fact]
    public void The_program_never_accepts_a_list_without_assets()
    {
        Assert.False(ReleaseOffers.CarriesDesktopAssets(null, BuildChannel.Release));
        Assert.False(ReleaseOffers.CarriesDesktopAssets([], BuildChannel.Nightly));
    }

    [Theory]
    [InlineData(BuildChannel.Release, "release")]
    [InlineData(BuildChannel.Nightly, "nightly")]
    public void Two_channels_have_a_package_channel_the_rest_have_none(BuildChannel channel, string name)
    {
        Assert.Equal(name, ReleaseOffers.PackageChannelOf(channel));
        Assert.Equal($"releases.{name}.json", ReleaseOffers.FeedAssetNameOf(name));
    }

    [Fact]
    public void No_other_channel_has_a_package_channel()
    {
        Assert.Null(ReleaseOffers.PackageChannelOf(BuildChannel.Beta));
        Assert.Null(ReleaseOffers.PackageChannelOf(BuildChannel.Dev));
    }
}
