using Klarix.Api.Versioning;

namespace Klarix.Api.Tests.Versioning;

// The five-segment version scheme vYear.Month.Commit.Prompts.Lines and the channel-aware update order.
public class VersionIdTests
{
    [Theory]
    [InlineData("v2026.11.12", 2026, 11, 12, 0, 0)]
    [InlineData("2026.11.12", 2026, 11, 12, 0, 0)]
    [InlineData("V2026.11.12", 2026, 11, 12, 0, 0)]
    [InlineData("v2026.11.12.13.557", 2026, 11, 12, 13, 557)]
    [InlineData("2026.11.12.13.557", 2026, 11, 12, 13, 557)]
    [InlineData("v2026.11.12.13.557 (β)", 2026, 11, 12, 13, 557)]
    [InlineData("v2026.11.12.13.557 (α)", 2026, 11, 12, 13, 557)]
    [InlineData("v2026.11.12.13.557 (</>)", 2026, 11, 12, 13, 557)]
    [InlineData("v2026.11.12.13.557-beta", 2026, 11, 12, 13, 557)]
    [InlineData("v2026.11.12 · Docker, Windows", 2026, 11, 12, 0, 0)]
    [InlineData("  v2026.1.5  ", 2026, 1, 5, 0, 0)]
    [InlineData("v2026.8.26.38", 2026, 8, 26, 38, 0)]          // four segments: the scheme before version.txt existed
    [InlineData("v2026.11.12.", 2026, 11, 12, 0, 0)]            // a trailing dot is tolerated
    public void TryParse_reads_every_accepted_notation(string text, int year, int month, int commit, int prompts, int lines)
    {
        Assert.True(VersionId.TryParse(text, out var id));
        Assert.Equal(new VersionId(year, month, commit, prompts, lines), id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("v")]
    [InlineData("latest")]
    [InlineData("vNEXT")]
    [InlineData("v2026")]
    [InlineData("v2026.11")]                       // fewer than three segments
    [InlineData("v2026.11.12.13.557.9")]           // more than five segments
    [InlineData("v2026.13.1")]                     // month out of range
    [InlineData("v2026.0.1")]
    [InlineData("v1999.11.1")]                     // year before 2000
    [InlineData("v2026.11.-1")]
    [InlineData("v2026..12")]
    [InlineData("v2026.11.99999999999")]           // overflows int
    public void TryParse_rejects_everything_else(string? text)
    {
        Assert.False(VersionId.TryParse(text, out var id));
        Assert.Equal(default, id);
    }

    [Fact]
    public void Comparison_inside_a_channel_is_numeric_per_segment_not_textual()
    {
        var nine = new VersionId(2026, 11, 9, 0, 0);
        var ten = new VersionId(2026, 11, 10, 0, 0);
        Assert.True(nine.CompareWithinChannel(ten) < 0);
        Assert.True(ten.CompareWithinChannel(nine) > 0);
        Assert.Equal(0, ten.CompareWithinChannel(ten));
    }

    [Theory]
    [InlineData(2026, 11, 12, 13, 557, 2027, 1, 1, 0, 0, -1)]   // year first
    [InlineData(2026, 11, 12, 0, 0, 2026, 12, 1, 0, 0, -1)]     // then month
    [InlineData(2026, 11, 12, 0, 0, 2026, 11, 13, 0, 0, -1)]    // then commit
    [InlineData(2026, 11, 12, 13, 0, 2026, 11, 12, 14, 0, -1)]  // then prompts
    [InlineData(2026, 11, 12, 13, 557, 2026, 11, 12, 13, 558, -1)] // then lines
    [InlineData(2026, 11, 12, 13, 557, 2026, 11, 12, 13, 557, 0)]
    public void Comparison_inside_a_channel_uses_all_five_segments_in_order(
        int y1, int m1, int c1, int p1, int l1, int y2, int m2, int c2, int p2, int l2, int expectedSign)
    {
        var a = new VersionId(y1, m1, c1, p1, l1);
        var b = new VersionId(y2, m2, c2, p2, l2);
        Assert.Equal(expectedSign, Math.Sign(a.CompareWithinChannel(b)));
        Assert.Equal(-expectedSign, Math.Sign(b.CompareWithinChannel(a)));
    }

    [Fact]
    public void Old_four_segment_headings_sort_below_every_current_version()
    {
        VersionId.TryParse("v2026.8.26.38", out var old);
        VersionId.TryParse("v2026.11.1", out var current);
        Assert.True(old.CompareWithinChannel(current) < 0);
    }

    [Fact]
    public void For_updates_the_same_commit_ranks_release_above_beta_above_nightly()
    {
        var release = new VersionId(2026, 11, 12, 0, 0);
        var beta = new VersionId(2026, 11, 12, 13, 557);
        var nightly = new VersionId(2026, 11, 12, 99, 9999);   // high counters must not lift a nightly above a beta

        Assert.True(VersionId.CompareForUpdate(release, BuildChannel.Release, beta, BuildChannel.Beta) > 0);
        Assert.True(VersionId.CompareForUpdate(beta, BuildChannel.Beta, nightly, BuildChannel.Nightly) > 0);
        Assert.True(VersionId.CompareForUpdate(release, BuildChannel.Release, nightly, BuildChannel.Nightly) > 0);
    }

    [Fact]
    public void For_updates_a_newer_commit_wins_over_a_more_stable_channel()
    {
        var oldRelease = new VersionId(2026, 11, 12, 0, 0);
        var newNightly = new VersionId(2026, 11, 13, 1, 10);
        Assert.True(VersionId.CompareForUpdate(newNightly, BuildChannel.Nightly, oldRelease, BuildChannel.Release) > 0);
    }

    [Fact]
    public void For_updates_the_year_decides_before_the_commit()
    {
        var lastYear = new VersionId(2026, 12, 400, 0, 0);
        var thisYear = new VersionId(2027, 1, 2, 0, 0);
        Assert.True(VersionId.CompareForUpdate(thisYear, BuildChannel.Release, lastYear, BuildChannel.Release) > 0);
    }

    [Fact]
    public void Inside_one_channel_the_counters_break_ties()
    {
        var a = new VersionId(2026, 11, 12, 13, 557);
        var b = new VersionId(2026, 11, 12, 13, 600);
        var c = new VersionId(2026, 11, 12, 14, 1);
        Assert.True(VersionId.CompareForUpdate(b, BuildChannel.Beta, a, BuildChannel.Beta) > 0);
        Assert.True(VersionId.CompareForUpdate(c, BuildChannel.Beta, b, BuildChannel.Beta) > 0);
        Assert.Equal(0, VersionId.CompareForUpdate(a, BuildChannel.Beta, a, BuildChannel.Beta));
    }

    [Fact]
    public void The_formatted_forms_are_release_and_five_segments()
    {
        var id = new VersionId(2026, 11, 12, 13, 557);
        Assert.Equal("v2026.11.12", id.ToRelease());
        Assert.Equal("v2026.11.12.13.557", id.ToFive());
        Assert.True(VersionId.TryParse(id.ToFive(), out var again));
        Assert.Equal(id, again);
    }

    [Fact]
    public void The_channel_order_is_dev_nightly_beta_release()
    {
        Assert.True(BuildChannel.Dev < BuildChannel.Nightly);
        Assert.True(BuildChannel.Nightly < BuildChannel.Beta);
        Assert.True(BuildChannel.Beta < BuildChannel.Release);
    }

    // ---------- static channel helpers ----------

    [Theory]
    [InlineData(BuildChannel.Nightly, "α")]
    [InlineData(BuildChannel.Beta, "β")]
    [InlineData(BuildChannel.Dev, "</>")]
    [InlineData(BuildChannel.Release, null)]
    public void Channel_symbols_are_alpha_beta_dev_and_none_for_a_release(BuildChannel channel, string? symbol)
    {
        Assert.Equal(symbol, VersionService.SymbolOf(channel));
    }

    [Theory]
    [InlineData(BuildChannel.Nightly, "nightly")]
    [InlineData(BuildChannel.Beta, "beta")]
    [InlineData(BuildChannel.Release, "release")]
    [InlineData(BuildChannel.Dev, "dev")]
    public void Channel_names_round_trip_through_ParseChannel(BuildChannel channel, string name)
    {
        Assert.Equal(name, VersionService.ChannelNameOf(channel));
        Assert.Equal(channel, VersionService.ParseChannel(name));
        Assert.Equal(channel, VersionService.ParseChannel("  " + name.ToUpperInvariant() + " "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("stable")]
    public void ParseChannel_returns_null_for_unknown_names(string? name)
    {
        Assert.Null(VersionService.ParseChannel(name));
    }

    [Theory]
    [InlineData("v2026.11.12.13.557", BuildChannel.Release, "v2026.11.12.13.557")]
    [InlineData("v2026.11.12.13.557", BuildChannel.Beta, "v2026.11.12.13.557 (β)")]
    [InlineData("v2026.11.12.13.557", BuildChannel.Nightly, "v2026.11.12.13.557 (α)")]
    [InlineData("v2026.11.12.13.557", BuildChannel.Dev, "v2026.11.12.13.557 (</>)")]
    public void Format_adds_the_symbol_in_parentheses_and_never_empty_parentheses(string version, BuildChannel channel, string expected)
    {
        Assert.Equal(expected, VersionService.Format(version, channel));
        Assert.DoesNotContain("()", VersionService.Format(version, channel));
    }
}
