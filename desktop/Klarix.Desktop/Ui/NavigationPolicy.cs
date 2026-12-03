namespace Klarix.Desktop.Ui;

public enum NavigationDecision
{
    /// <summary>Stays in the window.</summary>
    Allow,

    /// <summary>An ordinary web link to another site, or the manual: the default browser opens it, the window stays where it is.</summary>
    OpenExternally,

    /// <summary>Nothing happens (logged).</summary>
    Block,
}

/// <summary>
/// What the window may navigate to (contract 3.5) - pure, so every case is unit-tested. The window only ever shows its own origin (the
/// in-process server, in development the Vite dev server).
/// <list type="bullet">
/// <item>Inside the window: the own origin, <c>about:blank</c> and blobs of the own origin stay; everything else is blocked.</item>
/// <item>A new-window request (<c>target=_blank</c>): http/https to another site goes to the default browser; any other new window is
/// blocked, because a window of the program is never a second window.</item>
/// <item>The manual (own origin below <c>/handbuch/</c>) is a set of static pages without the program's frame: it always goes to the
/// default browser, whether it was asked for as a new window or as a navigation of the window itself (no way back inside a frameless window).</item>
/// <item><c>file:</c>, <c>data:</c>, <c>javascript:</c>, <c>mailto:</c>, app protocols and unparsable text are blocked everywhere.</item>
/// <item>The default browser only opens for a user gesture (a click on a link): WebView2 has no popup blocker, so page script alone could
/// otherwise start the browser with any address, as often as it likes.</item>
/// </list>
/// </summary>
internal static class NavigationPolicy
{
    public const string ManualPath = "/handbuch";

    public static NavigationDecision Decide(string? target, Uri ownOrigin, bool newWindow = false, bool userInitiated = true)
    {
        var decision = DecideTarget(target, ownOrigin, newWindow);
        return decision == NavigationDecision.OpenExternally && !userInitiated ? NavigationDecision.Block : decision;
    }

    private static NavigationDecision DecideTarget(string? target, Uri ownOrigin, bool newWindow)
    {
        if (string.IsNullOrWhiteSpace(target) || !Uri.TryCreate(target, UriKind.Absolute, out var uri)) return NavigationDecision.Block;

        if (uri.Scheme is "http" or "https")
        {
            if (SameOrigin(uri, ownOrigin))
            {
                if (IsManual(uri)) return NavigationDecision.OpenExternally;
                return newWindow ? NavigationDecision.Block : NavigationDecision.Allow;
            }
            return newWindow ? NavigationDecision.OpenExternally : NavigationDecision.Block;
        }

        if (newWindow) return NavigationDecision.Block;

        // The page's own empty frames and the blobs it creates itself (a generated file shown in the page)
        if (uri.AbsoluteUri == "about:blank") return NavigationDecision.Allow;
        if (uri.Scheme == "blob" && Uri.TryCreate(uri.AbsolutePath, UriKind.Absolute, out var inner)
            && inner.Scheme is "http" or "https" && SameOrigin(inner, ownOrigin))
        {
            return NavigationDecision.Allow;
        }
        return NavigationDecision.Block;
    }

    /// <summary>True for the manual's pages: the path is <c>/handbuch</c> or below it (compared after the URI parser resolved dot segments).</summary>
    internal static bool IsManual(Uri uri) =>
        uri.AbsolutePath.Equals(ManualPath, StringComparison.Ordinal) || uri.AbsolutePath.StartsWith(ManualPath + "/", StringComparison.Ordinal);

    internal static bool SameOrigin(Uri a, Uri b) =>
        string.Equals(a.Scheme, b.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
        && a.Port == b.Port;
}
