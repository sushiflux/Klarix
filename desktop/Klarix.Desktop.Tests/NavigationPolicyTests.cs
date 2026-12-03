using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

/// <summary>Contract 3.5: the navigation table. The own origin is the in-process server at 127.0.0.1:5000.</summary>
public sealed class NavigationPolicyTests
{
    private static readonly Uri Own = new("http://127.0.0.1:5000/");

    public static TheoryData<string?, bool, NavigationDecision> Table { get; } = new()
    {
        // Inside the window: only the own origin, about:blank and own blobs
        { "http://127.0.0.1:5000/", false, NavigationDecision.Allow },
        { "http://127.0.0.1:5000/accounts?x=1#top", false, NavigationDecision.Allow },
        { "HTTP://127.0.0.1:5000/Accounts", false, NavigationDecision.Allow },
        { "about:blank", false, NavigationDecision.Allow },
        { "blob:http://127.0.0.1:5000/3f2a-aa", false, NavigationDecision.Allow },
        { "blob:http://127.0.0.1:5001/3f2a-aa", false, NavigationDecision.Block },
        { "blob:https://evil.example/3f2a-aa", false, NavigationDecision.Block },
        // Another site, another port, another scheme or host spelling never stays in the window
        { "https://example.com/", false, NavigationDecision.Block },
        { "http://127.0.0.1:5001/", false, NavigationDecision.Block },
        { "http://localhost:5000/", false, NavigationDecision.Block },
        { "https://127.0.0.1:5000/", false, NavigationDecision.Block },
        { "http://127.0.0.1.evil.example:5000/", false, NavigationDecision.Block },
        { "http://user@127.0.0.1:5000@evil.example/", false, NavigationDecision.Block },
        // Never inside, in whatever form
        { "file:///C:/Windows/win.ini", false, NavigationDecision.Block },
        { "data:text/html,<script>1</script>", false, NavigationDecision.Block },
        { "javascript:alert(1)", false, NavigationDecision.Block },
        { "mailto:someone@example.com", false, NavigationDecision.Block },
        { "ms-settings:startupapps", false, NavigationDecision.Block },
        { "ftp://example.com/", false, NavigationDecision.Block },
        { "not a url", false, NavigationDecision.Block },
        { "/relative/path", false, NavigationDecision.Block },
        { "", false, NavigationDecision.Block },
        { null, false, NavigationDecision.Block },
        // New windows (target=_blank): other sites go to the default browser, everything else is dropped, the program has no second window
        { "https://example.com/page", true, NavigationDecision.OpenExternally },
        { "http://example.com/", true, NavigationDecision.OpenExternally },
        { "http://127.0.0.1:5001/", true, NavigationDecision.OpenExternally },
        { "http://127.0.0.1:5000/accounts", true, NavigationDecision.Block },
        { "http://127.0.0.1:5000/", true, NavigationDecision.Block },
        { "about:blank", true, NavigationDecision.Block },
        { "blob:http://127.0.0.1:5000/3f2a-aa", true, NavigationDecision.Block },
        { "file:///C:/x.html", true, NavigationDecision.Block },
        { "mailto:someone@example.com", true, NavigationDecision.Block },
        { "javascript:alert(1)", true, NavigationDecision.Block },
        { "data:text/html,x", true, NavigationDecision.Block },
        // The manual: static pages of the local server, always the default browser (as a new window and as a navigation of the window itself)
        { "http://127.0.0.1:5000/handbuch/de/index.html", true, NavigationDecision.OpenExternally },
        { "http://127.0.0.1:5000/handbuch/en/index.html#fints", true, NavigationDecision.OpenExternally },
        { "http://127.0.0.1:5000/handbuch", true, NavigationDecision.OpenExternally },
        { "http://127.0.0.1:5000/handbuch/de/index.html", false, NavigationDecision.OpenExternally },
        // Look-alikes of the manual path are ordinary pages of the app
        { "http://127.0.0.1:5000/handbuch-x/", false, NavigationDecision.Allow },
        { "http://127.0.0.1:5000/handbuchx", true, NavigationDecision.Block },
        { "http://127.0.0.1:5000/api/../handbuch/de/index.html", true, NavigationDecision.OpenExternally },
        { "http://127.0.0.1:5000/handbuch/../accounts", false, NavigationDecision.Allow },
        { "http://127.0.0.1:5000/%68andbuch/de/index.html", false, NavigationDecision.OpenExternally },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void Decision_table(string? target, bool newWindow, NavigationDecision expected) =>
        Assert.Equal(expected, NavigationPolicy.Decide(target, Own, newWindow));

    [Theory]
    [InlineData("https://example.com/page", true)]
    [InlineData("http://127.0.0.1:5001/", true)]
    [InlineData("http://127.0.0.1:5000/handbuch/de/index.html", true)]
    [InlineData("http://127.0.0.1:5000/handbuch/de/index.html", false)]
    public void Without_a_user_gesture_the_default_browser_never_opens(string target, bool newWindow)
    {
        // WebView2 has no popup blocker: page script alone (window.open, location) must not start the browser
        Assert.Equal(NavigationDecision.Block, NavigationPolicy.Decide(target, Own, newWindow, userInitiated: false));
        Assert.Equal(NavigationDecision.OpenExternally, NavigationPolicy.Decide(target, Own, newWindow, userInitiated: true));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5000/accounts", false, NavigationDecision.Allow)]
    [InlineData("about:blank", false, NavigationDecision.Allow)]
    [InlineData("https://example.com/", false, NavigationDecision.Block)]
    [InlineData("http://127.0.0.1:5000/accounts", true, NavigationDecision.Block)]
    public void The_gesture_changes_nothing_but_the_way_to_the_default_browser(string target, bool newWindow, NavigationDecision expected) =>
        Assert.Equal(expected, NavigationPolicy.Decide(target, Own, newWindow, userInitiated: false));

    [Fact]
    public void The_origin_of_a_development_run_is_the_vite_server()
    {
        var vite = new Uri("http://127.0.0.1:5320/");
        Assert.Equal(NavigationDecision.Allow, NavigationPolicy.Decide("http://127.0.0.1:5320/accounts", vite));
        // The in-process server's own address is another origin there: not the window's
        Assert.Equal(NavigationDecision.Block, NavigationPolicy.Decide("http://127.0.0.1:5321/", vite));
    }
}
