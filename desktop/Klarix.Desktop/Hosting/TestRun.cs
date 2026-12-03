using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// The one place that says what a test run of the real program is, and what only a test run (or a development run from the source tree) may do:
/// keep WebView2's override variables (remote debugging for the end-to-end suite), take a test source for updates, and log an external link
/// instead of starting the browser. A test run is the inactive test window (<c>KLARIX_TEST_WINDOW=inactive</c> on a chosen monitor) together with an
/// own data folder (<c>KLARIX_DESKTOP_DATA_DIR</c>; the program refuses a test run on the real one). A normal run has none of these powers,
/// whatever its environment says: a leftover variable of an old test session must not open a door in a program that holds the user's data.
/// </summary>
internal static class TestRun
{
    /// <summary>Pure rule: inactive test window and an own data folder.</summary>
    internal static bool IsTestRun(bool testWindowInactive, string? dataDirectoryOverride) =>
        testWindowInactive && !string.IsNullOrWhiteSpace(dataDirectoryOverride);

    /// <summary>The same rule for this process.</summary>
    public static bool Active => IsTestRun(DevMonitor.TestWindowInactive, DesktopPaths.DataDirectoryOverride());

    /// <summary>Pure rule: the test powers are open in a test run and in a development run from the source tree.</summary>
    internal static bool AllowsTestPowers(bool dev, bool testRun) => dev || testRun;
}
