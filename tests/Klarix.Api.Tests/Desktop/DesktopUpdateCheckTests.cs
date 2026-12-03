using Klarix.Api.Desktop;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using static Klarix.Api.Tests.Desktop.DesktopUpdateRig;
using static Klarix.Api.Tests.Desktop.ReleaseFeed;

namespace Klarix.Api.Tests.Desktop;

// What the update check offers each edition: the platform, the channel, the asset filter and the pack. The running build is a
// nightly of 2026 (version.txt swapped for the test); the invented releases are far newer.
[Collection(BaseDirectoryCollection.Name)]
public sealed class DesktopUpdateCheckTests : IDisposable
{
    private readonly BaseDirFile _version = new("version.txt", RunningFile);
    private readonly List<DesktopUpdateRig> _rigs = [];

    private DesktopUpdateRig NewRig(string build = "nightly", string installation = "nightly", bool desktop = true,
        DesktopUpdateSupport support = DesktopUpdateSupport.Supported, IReadOnlyDictionary<string, string?>? config = null, Uri? testSource = null)
    {
        var rig = new DesktopUpdateRig(build, installation, support, desktop, config, testSource);
        _rigs.Add(rig);
        return rig;
    }

    public void Dispose()
    {
        foreach (var rig in _rigs) rig.Dispose();
        _version.Dispose();
    }

    // ---------- platform from the edition ----------

    private static readonly Dictionary<string, string?> ContainerEnvironment = new()
    {
        ["HOST_OS"] = "Unraid",
        ["DOTNET_RUNNING_IN_CONTAINER"] = "true",
    };

    [Fact]
    public async Task The_program_is_windows_desktop_whatever_the_environment_says()
    {
        var rig = NewRig(config: ContainerEnvironment);
        var status = await rig.Checks.GetStatusAsync();

        Assert.Equal("windows-desktop", rig.Checks.Platform);
        Assert.Equal("windows-desktop", status.Platform);
        Assert.Equal("desktop", status.Install.Mode);
        Assert.Null(status.Command);
        Assert.NotNull(status.Desktop);
    }

    [Fact]
    public async Task The_server_still_reads_its_platform_from_the_environment_and_has_no_desktop_state()
    {
        var rig = NewRig(desktop: false, config: ContainerEnvironment);
        var status = await rig.Checks.GetStatusAsync();

        Assert.Equal("unraid", status.Platform);
        Assert.Equal("platform", status.Install.Mode);
        Assert.Null(status.Desktop);
    }

    // ---------- the release source ----------

    [Fact]
    public async Task The_release_list_comes_from_github_unless_the_host_names_a_loopback_test_source()
    {
        var github = NewRig();
        github.Feed.Set(Release(NightlyA));
        await github.CheckAsync();
        Assert.StartsWith("https://api.github.com/repos/sushiflux/Klarix/releases", github.Feed.Uris[0].ToString(), StringComparison.Ordinal);

        var test = NewRig(testSource: new Uri("http://127.0.0.1:5999/feed/"));
        test.Feed.Set(Release(NightlyA));
        await test.CheckAsync();
        Assert.StartsWith("http://127.0.0.1:5999/feed/repos/sushiflux/Klarix/releases", test.Feed.Uris[0].ToString(), StringComparison.Ordinal);

        // A local folder cannot answer a release list: the check keeps asking the product's own source.
        var folder = NewRig(testSource: new Uri(Path.GetTempPath()));
        folder.Feed.Set(Release(NightlyA));
        await folder.CheckAsync();
        Assert.StartsWith("https://api.github.com/repos/sushiflux/Klarix/releases", folder.Feed.Uris[0].ToString(), StringComparison.Ordinal);
    }

    // ---------- the channel the installation follows ----------

    [Fact]
    public async Task The_program_follows_its_installation_channel_and_not_the_channel_of_the_running_build()
    {
        // A release build that was installed from the nightly channel keeps getting nightlies.
        var nightlyUser = NewRig(build: "release", installation: "nightly");
        nightlyUser.Feed.Set(Release(NightlyA), Release("v2026.11.20"));
        var status = await nightlyUser.CheckAsync();
        Assert.Equal("nightly", status.CheckChannel);
        Assert.Equal(NightlyA, status.Latest!.Tag);

        // A nightly build installed from the release channel sees releases only.
        var releaseUser = NewRig(build: "nightly", installation: "release");
        releaseUser.Feed.Set(Release(NightlyA), Release(ReleaseA));
        status = await releaseUser.CheckAsync();
        Assert.Equal("release", status.CheckChannel);
        Assert.Equal(ReleaseA, status.Latest!.Tag);
        Assert.Equal("release", status.Latest.Channel);
        Assert.Equal("release", releaseUser.State.Channel);
    }

    [Fact]
    public async Task A_nightly_installation_takes_the_release_of_the_same_commit_over_the_nightly()
    {
        var rig = NewRig(installation: "nightly");
        rig.Feed.Set(Release("v2099.1.5.1.1-nightly"), Release("v2099.1.5"));

        var status = await rig.CheckAsync();

        Assert.Equal("v2099.1.5", status.Latest!.Tag);
        await rig.Coordinator.DownloadCompletion;
        Assert.Equal(new DesktopUpdateTarget("v2099.1.5", "release", "2099.1.5"), Assert.Single(rig.Host.Prepared));
    }

    // ---------- the asset filter ----------

    [Fact]
    public async Task The_program_offers_only_releases_that_carry_the_feed_file_of_their_package_channel()
    {
        var rig = NewRig(installation: "nightly");
        rig.Feed.Set(
            Release("v2099.1.9.3.3-nightly", desktop: false, compose: true),                  // a Docker-only release
            Release("v2099.1.8.2.2-nightly", noAssetsProperty: true),                         // no list of files at all
            Release("v2099.1.7.2.2-nightly", desktop: false),                                 // nothing attached yet
            Release(NightlyA),
            Release("v2099.1.2"));
        var status = await rig.CheckAsync();

        Assert.Equal(NightlyA, status.Latest!.Tag);
        Assert.True(status.UpdateAvailable);
    }

    [Fact]
    public async Task A_feed_file_of_the_other_package_channel_does_not_count()
    {
        var rig = NewRig(installation: "nightly");
        // The nightly tag carries only the release feed file: the page is wrong, nothing is offered.
        var wrong = ReleaseFeed.Release(NightlyA, desktop: false)
            .Replace("\"assets\":[]", "\"assets\":[{\"name\":\"releases.release.json\",\"size\":5}]");
        rig.Feed.Set(wrong);

        var status = await rig.CheckAsync();

        Assert.False(status.UpdateAvailable);
        Assert.Equal("up_to_date", status.Status);
        Assert.Empty(rig.Host.Prepared);
    }

    [Fact]
    public async Task A_tag_of_a_channel_the_program_does_not_ship_is_never_offered()
    {
        var rig = NewRig(installation: "nightly");
        // Even a page that carries every file name never makes this tag an offer.
        var other = "{\"tag_name\":\"v2099.1.5.1.1-beta\",\"assets\":[{\"name\":\"releases.nightly.json\",\"size\":1},{\"name\":\"releases.release.json\",\"size\":1},{\"name\":\"releases.beta.json\",\"size\":1}]}";
        rig.Feed.Set(other);

        var status = await rig.CheckAsync();

        Assert.False(status.UpdateAvailable);
        Assert.Null(status.Latest);
    }

    [Fact]
    public async Task The_server_offers_only_releases_that_carry_the_compose_file_and_judges_a_list_without_assets_by_its_tag()
    {
        var rig = NewRig(desktop: false);
        rig.Feed.Set(
            Release("v2099.1.9.3.3-nightly", desktop: true, compose: false),   // a program-only release
            Release(NightlyB, desktop: false, compose: true),
            Release(NightlyA, noAssetsProperty: true));
        var status = await rig.CheckAsync();
        Assert.Equal(NightlyB, status.Latest!.Tag);

        // Without the entry that carries the Compose file, only the one with no list of files is left.
        var onlyBare = NewRig(desktop: false);
        onlyBare.Feed.Set(Release("v2099.1.9.3.3-nightly", desktop: true, compose: false), Release(NightlyA, noAssetsProperty: true));
        Assert.Equal(NightlyA, (await onlyBare.CheckAsync()).Latest!.Tag);

        var none = NewRig(desktop: false);
        none.Feed.Set(Release("v2099.1.9.3.3-nightly", desktop: true, compose: false));
        Assert.False((await none.CheckAsync()).UpdateAvailable);
    }

    // ---------- the pack ----------

    [Fact]
    public async Task The_check_starts_the_download_of_exactly_that_package_and_names_its_size()
    {
        var rig = NewRig();
        rig.Feed.Set(Release(NightlyA, nupkgBytes: 51_234_567));
        var gate = rig.Script();

        var status = await rig.CheckAsync();
        await gate.Started;

        Assert.Equal("downloading", status.Desktop!.State);
        Assert.Equal(51_234_567, status.Desktop.BytesTotal);
        Assert.Equal("v2099.1.5.1.1", status.Desktop.Version);
        Assert.Equal(new DesktopUpdateTarget(NightlyA, "nightly", "2099.1.5-alpha.1.1"), Assert.Single(rig.Host.Prepared));
        gate.Release();
    }

    [Fact]
    public async Task A_release_without_the_full_package_is_still_offered_but_has_no_size()
    {
        var rig = NewRig(installation: "release");
        rig.Feed.Set(
            "{\"tag_name\":\"v2099.1.6\",\"assets\":[{\"name\":\"releases.release.json\",\"size\":9}]}");

        var status = await rig.CheckAsync();
        await rig.Coordinator.DownloadCompletion;

        Assert.Null(rig.State.BytesTotal);
        Assert.Equal("v2099.1.6", status.Latest!.Tag);
    }

    // ---------- never a downgrade ----------

    [Fact]
    public async Task Nothing_older_or_equal_is_ever_offered()
    {
        var rig = NewRig();
        rig.Feed.Set(Release(Running + "-nightly"), Release("v2026.11.12.12.999-nightly"), Release("v2026.10.4.9.9-nightly"), Release("v2026.11.11"));

        var status = await rig.CheckAsync();

        Assert.Equal("up_to_date", status.Status);
        Assert.False(status.UpdateAvailable);
        Assert.Equal("idle", status.Desktop!.State);
        Assert.Empty(rig.Host.Prepared);
    }

    // ---------- the schedule ----------

    private static readonly DateTime T0 = new(2030, 3, 4, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    // "start" in the program is every 12 hours since the last successful check, like on the server (the label says so).
    [InlineData("start", false, false, 3, false)]
    [InlineData("start", false, false, 11, false)]
    [InlineData("start", false, false, 12, true)]
    [InlineData("start", false, false, 30, true)]
    // ... and a check that never succeeded is tried again after the retry gap.
    [InlineData("start", true, false, 3, true)]
    // A failed download makes the next hourly look due, whatever the frequency says.
    [InlineData("start", false, true, 3, true)]
    [InlineData("daily", false, true, 3, true)]
    [InlineData("weekly", false, true, 3, true)]
    // daily and weekly count since the last successful check.
    [InlineData("daily", false, false, 23, false)]
    [InlineData("daily", false, false, 25, true)]
    [InlineData("weekly", false, false, 24 * 6, false)]
    [InlineData("weekly", false, false, 24 * 8, true)]
    // "manual" never, even after a failed download.
    [InlineData("manual", false, true, 100, false)]
    public void Due_checks_of_the_program_follow_the_schedule(string frequency, bool neverSucceeded, bool downloadFailed, int hoursSinceOk, bool due)
    {
        var now = T0.AddHours(hoursSinceOk);
        DateTime? lastOk = neverSucceeded ? null : T0;
        var lastAttempt = T0;

        Assert.Equal(due, UpdateCheckService.IsDue(frequency, lastOk, lastAttempt, now, downloadFailed));
    }

    [Fact]
    public void A_check_just_made_is_not_repeated_within_the_retry_gap_even_after_a_failed_download()
    {
        Assert.False(UpdateCheckService.IsDue("daily", null, T0, T0.AddMinutes(10), downloadFailed: true));
        Assert.True(UpdateCheckService.IsDue("daily", null, T0, T0.AddMinutes(31), downloadFailed: true));
    }

    [Fact]
    public async Task The_hourly_look_does_nothing_before_the_window_showed()
    {
        var rig = NewRig();
        rig.Feed.Set(Release(NightlyA));

        await rig.Checks.AutoCheckAsync(atStart: false);
        Assert.Equal(0, rig.Feed.Requests);

        await rig.Coordinator.WindowShownAsync();
        Assert.Equal(1, rig.Feed.Requests);
    }

    [Fact]
    public async Task After_the_window_check_the_hourly_look_repeats_every_12_hours_and_retries_a_failed_download()
    {
        var rig = NewRig();
        rig.Feed.Set(Release(NightlyA));
        var failing = rig.Script(new IOException("Disk full."));
        await rig.Coordinator.WindowShownAsync();
        failing.Release();
        await rig.Coordinator.DownloadCompletion;
        Assert.Equal("failed", rig.State.State);

        // Right after the failed download the retry gap holds, an hour later the hourly look tries again.
        rig.Time.Advance(TimeSpan.FromMinutes(5));
        await rig.Checks.AutoCheckAsync(atStart: false);
        Assert.Equal(1, rig.Feed.Requests);

        rig.Time.Advance(TimeSpan.FromHours(1));
        await rig.Checks.AutoCheckAsync(atStart: false);
        Assert.Equal(2, rig.Feed.Requests);
        await rig.Coordinator.DownloadCompletion;
        Assert.Equal("ready", rig.State.State);

        // Checked: "start" asks again only after 12 hours, like the label says (the same as on the server).
        rig.Time.Advance(TimeSpan.FromHours(11));
        await rig.Checks.AutoCheckAsync(atStart: false);
        Assert.Equal(2, rig.Feed.Requests);

        rig.Time.Advance(TimeSpan.FromHours(2));
        await rig.Checks.AutoCheckAsync(atStart: false);
        Assert.Equal(3, rig.Feed.Requests);
    }
}
