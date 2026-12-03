using System.Text.Json;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;

namespace Klarix.Api.Tests.Versioning;

// The release tag to package version mapping of the Windows program. The table lives in tests/fixtures/desktop-pack-versions.json
// and is read by the release script's tests too, so the two implementations cannot drift apart.
public class PackVersionTests
{
    private static readonly JsonElement Fixture = JsonDocument.Parse(
        File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "fixtures", "desktop-pack-versions.json"))).RootElement;

    public static TheoryData<string, string, string, string, string> Valid()
    {
        var data = new TheoryData<string, string, string, string, string>();
        foreach (var row in Fixture.GetProperty("valid").EnumerateArray())
            data.Add(row.GetProperty("tag").GetString()!, row.GetProperty("channel").GetString()!, row.GetProperty("packVersion").GetString()!,
                row.GetProperty("packageChannel").GetString()!, row.GetProperty("fullPackage").GetString()!);
        return data;
    }

    public static TheoryData<string> Refused()
    {
        var data = new TheoryData<string>();
        foreach (var tag in Fixture.GetProperty("refused").EnumerateArray()) data.Add(tag.GetString()!);
        return data;
    }

    [Theory]
    [MemberData(nameof(Valid))]
    public void The_fixture_rows_map_to_their_pack(string tag, string channel, string packVersion, string packageChannel, string fullPackage)
    {
        Assert.True(PackVersion.TryFromTag(tag, out var pack));
        Assert.Equal(tag, pack.Tag);
        Assert.Equal(channel, ReleaseOffers.ChannelNameOf(pack.Channel));
        Assert.Equal(packVersion, pack.Version);
        Assert.Equal(packageChannel, pack.PackageChannel);
        Assert.Equal(fullPackage, pack.FullPackageName);
        Assert.Equal($"releases.{packageChannel}.json", pack.FeedAssetName);
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void Any_other_tag_shape_is_refused(string tag) => Assert.False(PackVersion.TryFromTag(tag, out _));

    [Fact]
    public void A_missing_tag_is_refused() => Assert.False(PackVersion.TryFromTag(null, out _));

    [Fact]
    public void The_fixture_has_the_two_example_rows_of_the_contract()
    {
        Assert.True(PackVersion.TryFromTag("v2026.12.20", out var release));
        Assert.Equal("2026.12.20", release.Version);
        Assert.True(PackVersion.TryFromTag("v2026.12.14.0.123-nightly", out var nightly));
        Assert.Equal("2026.12.14-alpha.0.123", nightly.Version);
    }

    [Fact]
    public void The_pack_version_of_a_running_build_uses_the_same_mapping()
    {
        Assert.Equal("2026.11.12", PackVersion.Of(new VersionId(2026, 11, 12, 13, 557), BuildChannel.Release));
        Assert.Equal("2026.11.12-alpha.13.557", PackVersion.Of(new VersionId(2026, 11, 12, 13, 557), BuildChannel.Nightly));
        Assert.Null(PackVersion.Of(new VersionId(2026, 11, 12, 13, 557), BuildChannel.Dev));
        Assert.Null(PackVersion.Of(new VersionId(2026, 11, 12, 13, 557), BuildChannel.Beta));
    }

    // ---------- package order (SemVer 2, the order the installer library applies) ----------

    [Theory]
    [InlineData("2026.12.20", "2026.12.14", 1)]
    [InlineData("2026.12.14", "2026.12.14", 0)]
    [InlineData("2026.12.13", "2026.12.14", -1)]
    [InlineData("2026.12.14", "2026.12.14-alpha.0.123", 1)]                 // a release is above a nightly of the same commit
    [InlineData("2026.12.14-alpha.0.124", "2026.12.14-alpha.0.123", 1)]
    [InlineData("2026.12.14-alpha.1.1", "2026.12.14-alpha.0.9999", 1)]      // numeric parts compare as numbers, not as text
    [InlineData("2026.12.14-alpha.0.9", "2026.12.14-alpha.0.10", -1)]
    [InlineData("2026.12.15-alpha.0.1", "2026.12.14", 1)]                   // a nightly of a later commit is above the release
    [InlineData("2026.12.14-alpha.0", "2026.12.14-alpha.0.1", -1)]          // a shorter label is below
    [InlineData("2026.12.14+build.5", "2026.12.14", 0)]                     // build metadata is ignored
    [InlineData("2026.12.100", "2026.12.99", 1)]
    public void Compare_orders_pack_versions_like_SemVer(string a, string b, int expected)
    {
        Assert.Equal(expected, Math.Sign(PackVersion.Compare(a, b)!.Value));
        Assert.Equal(-expected, Math.Sign(PackVersion.Compare(b, a)!.Value));
        Assert.Equal(expected > 0, PackVersion.IsNewer(a, b));
    }

    [Theory]
    [InlineData(null, "2026.12.14")]
    [InlineData("2026.12.14", null)]
    [InlineData("v2026.12.14", "2026.12.14")]
    [InlineData("2026.12", "2026.12.14")]
    [InlineData("garbage", "2026.12.14")]
    public void An_unreadable_version_is_never_newer(string? a, string? b)
    {
        Assert.Null(PackVersion.Compare(a, b));
        Assert.False(PackVersion.IsNewer(a, b));
    }

    [Theory]
    [InlineData("v2099.1.5.1.1-nightly", "v2026.11.12.13.557-nightly")]
    [InlineData("v2026.11.12", "v2026.11.12.13.557-nightly")]
    [InlineData("v2026.12.30", "v2026.12.4.2.9-nightly")]
    [InlineData("v2026.12.3.0.0-nightly", "v2026.12.3")]                    // same commit: the nightly is below the release
    public void The_order_of_the_packs_agrees_with_the_order_of_the_app(string candidate, string running)
    {
        // The app orders by ReleaseOffers.IsNewer, the installer library by the pack version: where they disagree a
        // package would be offered by one and refused by the other.
        Assert.True(PackVersion.TryFromTag(candidate, out var c));
        Assert.True(PackVersion.TryFromTag(running, out var r));
        Assert.True(ReleaseOffers.TryParseTag(candidate, out var co));
        Assert.True(ReleaseOffers.TryParseTag(running, out var ro));
        Assert.Equal(ReleaseOffers.IsNewer(co, ro.Id, ro.Channel), PackVersion.IsNewer(c.Version, r.Version));
        Assert.Equal(ReleaseOffers.IsNewer(ro, co.Id, co.Channel), PackVersion.IsNewer(r.Version, c.Version));
    }
}
