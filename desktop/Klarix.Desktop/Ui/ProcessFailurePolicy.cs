using Microsoft.Web.WebView2.Core;

namespace Klarix.Desktop.Ui;

/// <summary>What the window does about a failed WebView2 process.</summary>
internal enum ProcessFailureAction
{
    /// <summary>Only log it: WebView2 recreates the process itself (GPU, utility, sandbox helper) or the failure is not the main page's.</summary>
    LogOnly,
    /// <summary>The page's render process died or hangs: reload the page.</summary>
    Reload,
    /// <summary>Nothing left to recover (browser process gone, or the page keeps failing): error dialog and close.</summary>
    Fatal,
}

/// <summary>
/// Contract 3.4 as a decision: only the browser process ending takes the program down. The main frame's render process is recovered by a
/// reload, but not forever: a page that fails <see cref="MaxReloads"/> times within <see cref="Window"/> is treated as broken, otherwise
/// a crash on load (or the "unresponsive" event, which WebView2 repeats every few seconds) would reload in a loop. Every other kind is
/// documented by WebView2 as recreated automatically, so it is logged and the window carries on (a GPU reset after a driver update or a
/// resume from sleep must not close the program and lose what the user typed).
/// </summary>
internal sealed class ProcessFailurePolicy
{
    internal const int MaxReloads = 3;
    internal static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private readonly Queue<DateTime> _reloads = new();

    /// <summary>Decides for one failure at <paramref name="now"/>; remembers the reloads it asked for. Call on the UI thread.</summary>
    public ProcessFailureAction Decide(CoreWebView2ProcessFailedKind kind, DateTime now)
    {
        switch (kind)
        {
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                return ProcessFailureAction.Fatal;
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
                while (_reloads.Count > 0 && now - _reloads.Peek() > Window) _reloads.Dequeue();
                if (_reloads.Count >= MaxReloads) return ProcessFailureAction.Fatal;
                _reloads.Enqueue(now);
                return ProcessFailureAction.Reload;
            default:
                return ProcessFailureAction.LogOnly;
        }
    }
}
