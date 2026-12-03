using Klarix.Desktop.Hosting;
using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

/// <summary>What only a test run (or a development run) may do: WebView2 overrides, a test source for updates, external links logged instead of opened.</summary>
public sealed class TestRunTests
{
    private static readonly string[] AllSix =
    [
        "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER", "WEBVIEW2_USER_DATA_FOLDER",
        "WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER", "WEBVIEW2_RELEASE_CHANNELS", "WEBVIEW2_CHANNEL_SEARCH_KIND",
    ];

    /// <summary>A fake process environment with every override variable set (the values are never in a result or a log line).</summary>
    private sealed class FakeEnvironment
    {
        public Dictionary<string, string> Values { get; } = AllSix.ToDictionary(n => n, n => $"secret-value-of-{n}", StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<string> Strip(bool dev, bool testWindowInactive, string? dataDirectory) =>
            WebViewOverrides.Strip(
                TestRun.AllowsTestPowers(dev, TestRun.IsTestRun(testWindowInactive, dataDirectory)),
                name => Values.GetValueOrDefault(name),
                name => Values.Remove(name));
    }

    [Fact]
    public void The_six_variables_are_exactly_the_ones_the_hardening_names()
    {
        Assert.Equal(AllSix.Order(StringComparer.Ordinal), WebViewOverrides.Variables.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(false, false, null)]
    [InlineData(false, false, "")]
    [InlineData(false, false, "   ")]
    [InlineData(false, false, "C:\\data")]
    [InlineData(false, true, null)]
    [InlineData(false, true, "")]
    [InlineData(false, true, "  ")]
    public void A_normal_run_removes_all_six_and_names_them(bool dev, bool testWindow, string? dataDirectory)
    {
        var environment = new FakeEnvironment();

        var removed = environment.Strip(dev, testWindow, dataDirectory);

        Assert.Equal(AllSix.Order(StringComparer.Ordinal), removed.Order(StringComparer.Ordinal));
        Assert.Empty(environment.Values);
        var line = WebViewOverrides.LogLine(removed)!;
        foreach (var name in AllSix) Assert.Contains(name, line);
        Assert.DoesNotContain("secret-value", line);
    }

    [Fact]
    public void A_development_run_keeps_them()
    {
        var environment = new FakeEnvironment();

        var removed = environment.Strip(dev: true, testWindowInactive: false, dataDirectory: null);

        Assert.Empty(removed);
        Assert.Equal(6, environment.Values.Count);
        Assert.Null(WebViewOverrides.LogLine(removed));
    }

    [Fact]
    public void A_test_run_with_an_own_data_folder_keeps_them()
    {
        var environment = new FakeEnvironment();

        var removed = environment.Strip(dev: false, testWindowInactive: true, dataDirectory: "C:\\temp\\klarix-desk-1");

        Assert.Empty(removed);
        Assert.Equal(6, environment.Values.Count);
    }

    [Fact]
    public void A_test_window_without_a_data_folder_removes_them()
    {
        var environment = new FakeEnvironment();

        Assert.Equal(6, environment.Strip(dev: false, testWindowInactive: true, dataDirectory: null).Count);
        Assert.Empty(environment.Values);
    }

    [Fact]
    public void A_data_folder_without_the_test_window_removes_them()
    {
        var environment = new FakeEnvironment();

        Assert.Equal(6, environment.Strip(dev: false, testWindowInactive: false, dataDirectory: "C:\\temp\\klarix-desk-1").Count);
        Assert.Empty(environment.Values);
    }

    [Fact]
    public void Only_the_variables_that_are_set_are_removed_and_named()
    {
        var environment = new FakeEnvironment();
        environment.Values.Remove("WEBVIEW2_USER_DATA_FOLDER");
        environment.Values.Remove("WEBVIEW2_RELEASE_CHANNELS");
        environment.Values["UNRELATED_VARIABLE"] = "stays";

        var removed = environment.Strip(dev: false, testWindowInactive: false, dataDirectory: null);

        Assert.Equal(4, removed.Count);
        Assert.DoesNotContain("WEBVIEW2_USER_DATA_FOLDER", removed);
        Assert.Equal(["UNRELATED_VARIABLE"], environment.Values.Keys);
    }

    [Fact]
    public void Nothing_set_means_nothing_removed_and_no_log_line()
    {
        var removed = WebViewOverrides.Strip(keep: false, _ => null, _ => Assert.Fail("nothing is set, nothing to remove"));

        Assert.Empty(removed);
        Assert.Null(WebViewOverrides.LogLine(removed));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void Test_powers_belong_to_a_development_run_and_a_test_run_only(bool dev, bool testRun, bool expected)
    {
        Assert.Equal(expected, TestRun.AllowsTestPowers(dev, testRun));
    }

    [Theory]
    [InlineData(true, "C:\\temp\\x", true)]
    [InlineData(true, null, false)]
    [InlineData(true, "", false)]
    [InlineData(false, "C:\\temp\\x", false)]
    [InlineData(false, null, false)]
    public void A_test_run_is_the_inactive_test_window_together_with_an_own_data_folder(bool window, string? folder, bool expected)
    {
        Assert.Equal(expected, TestRun.IsTestRun(window, folder));
    }

    // ---- the test source for updates ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("http://127.0.0.1:5999/")]
    [InlineData("C:\\feed")]
    [InlineData("https://example.com/feed/")]
    public void A_normal_run_ignores_the_update_feed_and_says_why(string value)
    {
        var choice = UpdateFeed.Gate(value, allowed: false, _ => true);

        Assert.Null(choice.Source);
        Assert.False(string.IsNullOrEmpty(choice.Ignored));
        var line = UpdateFeed.LogLine(choice)!;
        Assert.Contains("KLARIX_UPDATE_FEED", line);
        Assert.Contains("GitHub", line);
    }

    [Theory]
    [InlineData("http://127.0.0.1:5999/", "http://127.0.0.1:5999/")]
    [InlineData("http://127.0.0.1:5999", "http://127.0.0.1:5999/")]
    public void A_test_run_or_a_development_run_takes_the_update_feed(string value, string expected)
    {
        var choice = UpdateFeed.Gate(value, allowed: true, _ => true);

        Assert.Equal(expected, choice.Source?.AbsoluteUri);
        Assert.Null(choice.Ignored);
    }

    [Fact]
    public void Where_the_feed_is_allowed_the_shape_rules_still_apply()
    {
        var choice = UpdateFeed.Gate("http://example.com/feed/", allowed: true, _ => true);

        Assert.Null(choice.Source);
        Assert.Contains("http://127.0.0.1", choice.Ignored);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("  ", true)]
    public void No_value_is_no_message_in_either_kind_of_run(string? value, bool allowed)
    {
        var choice = UpdateFeed.Gate(value, allowed, _ => true);

        Assert.Null(choice.Source);
        Assert.Null(choice.Ignored);
        Assert.Null(UpdateFeed.LogLine(choice));
    }

    // ---- external links --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_test_run_logs_an_external_address_instead_of_starting_the_browser()
    {
        var action = ExternalLinks.Decide("https://example.org/path?q=1", testRun: true, out var uri);

        Assert.Equal(ExternalOpenAction.LogOnly, action);
        Assert.Equal("Extern geöffnet (Test): https://example.org/path?q=1", ExternalLinks.TestLogLine(uri!));
    }

    [Fact]
    public void A_normal_run_opens_the_default_browser()
    {
        Assert.Equal(ExternalOpenAction.Launch, ExternalLinks.Decide("https://example.org/", testRun: false, out var uri));
        Assert.Equal("https://example.org/", uri!.AbsoluteUri);
        Assert.Equal(ExternalOpenAction.Launch, ExternalLinks.Decide("http://127.0.0.1:5000/handbuch/de/", testRun: false, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an address")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:someone@example.org")]
    [InlineData("ms-settings:privacy")]
    public void Anything_but_http_and_https_is_ignored_in_every_kind_of_run(string? url)
    {
        Assert.Equal(ExternalOpenAction.Ignore, ExternalLinks.Decide(url, testRun: false, out var uri));
        Assert.Null(uri);
        Assert.Equal(ExternalOpenAction.Ignore, ExternalLinks.Decide(url, testRun: true, out _));
    }
}
