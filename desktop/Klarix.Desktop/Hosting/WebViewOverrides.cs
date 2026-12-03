namespace Klarix.Desktop.Hosting;

/// <summary>
/// WebView2 reads a set of environment variables of the process and lets them override how it starts: extra browser arguments (among them
/// <c>--remote-debugging-port</c>, which hands the whole signed-in page to every local process), another runtime, another profile folder, a script
/// debugger pipe. A normal run of the program takes them out of its own environment before the first WebView2 call, so nothing a shell, a shortcut
/// or a parent process left there can switch remote debugging on. They stay in a development run and in a test run (<see cref="TestRun"/>).
/// </summary>
internal static class WebViewOverrides
{
    internal static readonly IReadOnlyList<string> Variables =
    [
        "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS",
        "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER",
        "WEBVIEW2_USER_DATA_FOLDER",
        "WEBVIEW2_PIPE_FOR_SCRIPT_DEBUGGER",
        "WEBVIEW2_RELEASE_CHANNELS",
        "WEBVIEW2_CHANNEL_SEARCH_KIND",
    ];

    /// <summary>
    /// Removes the variables that are set from the process and returns their names (never their values); nothing is touched when
    /// <paramref name="keep"/> is true. <paramref name="get"/> and <paramref name="remove"/> are injected so the rule is testable without the real environment.
    /// </summary>
    internal static IReadOnlyList<string> Strip(bool keep, Func<string, string?> get, Action<string> remove)
    {
        if (keep) return [];
        var removed = new List<string>();
        foreach (var name in Variables)
        {
            if (get(name) is null) continue;
            remove(name);
            removed.Add(name);
        }
        return removed;
    }

    /// <summary>Strips the real environment of this process; returns the names that were removed.</summary>
    public static IReadOnlyList<string> StripFromProcess(bool dev) =>
        Strip(TestRun.AllowsTestPowers(dev, TestRun.Active), Environment.GetEnvironmentVariable, name => Environment.SetEnvironmentVariable(name, null));

    /// <summary>The log line for the removed names; null when none was set.</summary>
    internal static string? LogLine(IReadOnlyList<string> removed) =>
        removed.Count == 0
            ? null
            : $"Aus Sicherheitsgründen wurden WebView2-Umgebungsvariablen entfernt und nicht angewendet: {string.Join(", ", removed)}. Sie gelten nur in einem Testlauf oder in der Entwicklung.";
}
