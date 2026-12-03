namespace Klarix.Desktop.Ui;

/// <summary>What the program does with an address that is to open in the default browser.</summary>
internal enum ExternalOpenAction
{
    /// <summary>Not an http/https address: nothing happens.</summary>
    Ignore,

    /// <summary>A test run: the address is only written to the log, no browser starts (the suite reads it back).</summary>
    LogOnly,

    /// <summary>A normal run: the default browser opens it.</summary>
    Launch,
}

/// <summary>The decision for <see cref="Dialogs.OpenInBrowser"/> - pure, so the switch between a test run and a normal run is unit-tested.</summary>
internal static class ExternalLinks
{
    /// <summary>The start of the log line a test run writes for every address it would have opened; the suite looks for it.</summary>
    internal const string TestLogPrefix = "Extern geöffnet (Test): ";

    internal static ExternalOpenAction Decide(string? url, bool testRun, out Uri? uri)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme is not ("http" or "https"))
        {
            uri = null;
            return ExternalOpenAction.Ignore;
        }
        return testRun ? ExternalOpenAction.LogOnly : ExternalOpenAction.Launch;
    }

    internal static string TestLogLine(Uri uri) => TestLogPrefix + uri.AbsoluteUri;
}
