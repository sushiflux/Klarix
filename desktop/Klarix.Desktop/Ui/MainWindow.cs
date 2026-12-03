using System.Runtime.InteropServices;
using Klarix.Api.Desktop;
using Klarix.Desktop.Hosting;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace Klarix.Desktop.Ui;

/// <summary>
/// The program window: the loading view first, then the app in WebView2. It starts the in-process server, sets the per-run cookie in the
/// WebView before the first navigation, shows the UI once the page has said <c>shell.ready</c>, and only ever navigates inside its own
/// origin (<see cref="NavigationPolicy"/>). Closing stops the server gracefully while the loading view says so; size, position and the
/// maximised state are remembered in window.json (never in a test run).
/// <para>
/// Window chrome (contract 3.1/3.2, variant C): a normal resizable top-level window whose caption is removed in <c>WM_NCCALCSIZE</c> - left,
/// right and bottom keep the invisible resize frame, the top has none (maximised: exactly the frame, so nothing overhangs the screen). The
/// page's header is the title bar (<c>app-region: drag</c>, <c>IsNonClientRegionSupportEnabled</c>); the top resize edge is answered by
/// WebView2 itself (the 4 px strip of the spike was found unnecessary). Shadow, 1 px border, rounded corners, snapping, Alt+Space and Win+arrows are
/// the system's. <see cref="IntegratedTitleBar"/> is the one switch to fall back to variant A (system title bar in the Klarix colours).
/// </para>
/// </summary>
internal sealed class MainWindow : Form
{
    /// <summary>Variant C of the title bar. Variant A (the fallback of contract 3.1) would set this to false and add the DWM caption colours.</summary>
    internal const bool IntegratedTitleBar = true;

    private const string DownloadPage = "https://developer.microsoft.com/microsoft-edge/webview2/";

    /// <summary>How long the page has to say <c>shell.ready</c> after the navigation completed (contract 3.2).</summary>
    internal static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(15);

    /// <summary>The height of the top drag band of the loading view, in epx: the same as the page's header, so the window can be moved while it loads.</summary>
    private const int LoadingDragBand = 56;

    /// <summary>The names of WebView2's context-menu entries that stay (editing only); everything browser-like is removed.</summary>
    private static readonly HashSet<string> EditMenuItems = new(StringComparer.Ordinal)
    {
        "cut", "copy", "paste", "pasteAsPlainText", "selectAll", "undo", "redo", "delete",
    };

    private readonly DesktopOptions _options;
    private readonly DesktopPaths _paths;
    private readonly IServerLauncher _launcher;
    private readonly DesktopHostBridge _host;
    private readonly LoadingView _loading;
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource _pageReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<string> _dropped = [];
    private ProgramSettings _settings;
    private Palette _palette;
    private WebView2? _web;
    private IProgramServer? _server;
    private Task? _startTask;
    private Uri? _ownOrigin;
    private volatile bool _shutdownStarted;
    private readonly ProcessFailurePolicy _processFailures = new();
    private bool _canClose;
    private bool _wasMaximized;
    private bool _applyUpdate;
    private int _exitCode;

    public MainWindow(DesktopOptions options, DesktopPaths paths, IServerLauncher launcher, DesktopHostBridge host, ProgramSettings settings)
    {
        _options = options;
        _paths = paths;
        _launcher = launcher;
        _host = host;
        _settings = settings;
        _palette = Palette.For(settings.Theme);
        _host.CloseForUpdateRequested += OnCloseForUpdateRequested;

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        Text = options.Dev ? $"{Texts.Product} (Dev)" : Texts.Product;
        BackColor = _palette.TopBar;
        StartPosition = FormStartPosition.Manual;
        Name = "mainWindow";
        // WinForms re-sends the form's own Icon now and then (title, DPI); with none set it falls back to the apphost's generic one. The exact sizes follow in ApplyWindowIcons
        Icon = Chrome.IconAt(32);
        ShowInTaskbar = !DevMonitor.TestWindowInactive || DevMonitor.TestTaskbarButton;

        _loading = new LoadingView(_palette) { Status = Texts.Starting };
        Controls.Add(_loading);

        var screens = Screen.AllScreens;
        var primary = Screen.PrimaryScreen ?? screens[0];
        var scale = DeviceDpi / 96f;
        var defaultSize = OuterSizeFor(new Size((int)Math.Round(WindowPlacement.DefaultClient.Width * scale), (int)Math.Round(WindowPlacement.DefaultClient.Height * scale)), (uint)DeviceDpi);
        if (DevMonitor.WorkingArea() is { } devArea)
        {
            // Development/test run on a chosen monitor: centred there, never maximised, nothing remembered or restored
            Bounds = WindowPlacement.Resolve(null, [devArea], devArea, defaultSize).Bounds;
        }
        else
        {
            var (bounds, maximized) = WindowPlacement.Resolve(StoredWindow.Load(paths.WindowStateFile), [.. screens.Select(s => s.WorkingArea)], primary.WorkingArea, defaultSize);
            Bounds = bounds;
            if (maximized) WindowState = FormWindowState.Maximized;
            _wasMaximized = maximized;
        }
        // Started by "Start with Windows": minimised in the taskbar, never activated
        if (options.Autostart) WindowState = FormWindowState.Minimized;

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    /// <summary>0 = closed normally, 1 = the program could not start or ended on an error.</summary>
    public int ExitCode => _exitCode;

    /// <summary>Messages of the page that were dropped (foreign origin, bad shape); one entry per kind and reason, for the log and the tests.</summary>
    internal IReadOnlyList<string> DroppedMessages => _dropped;

    /// <summary>The page has said <c>shell.ready</c>.</summary>
    internal Task PageReady => _pageReady.Task;

    internal WebView2? Web => _web;

    internal Task? StartTask => _startTask;

    // ---- chrome -------------------------------------------------------------------------------------------------------------------

    /// <summary>The invisible resize frame the system keeps on the left, right and bottom: the standard frame plus the padded border, at the window's DPI.</summary>
    internal static (int X, int Y) FrameThickness(uint dpi) =>
        (Native.GetSystemMetricsForDpi(Native.SM_CXSIZEFRAME, dpi) + Native.GetSystemMetricsForDpi(Native.SM_CXPADDEDBORDER, dpi),
         Native.GetSystemMetricsForDpi(Native.SM_CYSIZEFRAME, dpi) + Native.GetSystemMetricsForDpi(Native.SM_CXPADDEDBORDER, dpi));

    /// <summary>The outer window size that gives <paramref name="client"/>: no caption, so only the side and bottom frames come on top.</summary>
    internal static Size OuterSizeFor(Size client, uint dpi)
    {
        var (x, y) = FrameThickness(dpi);
        return IntegratedTitleBar ? new Size(client.Width + 2 * x, client.Height + y) : client;
    }

    protected override void WndProc(ref Message m)
    {
        if (IntegratedTitleBar)
        {
            switch (m.Msg)
            {
                case Native.WM_NCCALCSIZE when m.WParam != 0:
                {
                    // Remove only the caption: the system computes the client area (left, right, bottom keep the standard frame), then the top
                    // is set to 0 (normal) or to the frame thickness (maximised: the window rectangle overhangs the screen by the frame on every
                    // side, so the client must start one frame below the proposed top to land exactly on the working area)
                    var proposedTop = Marshal.PtrToStructure<Native.NcCalcSizeParams>(m.LParam).Proposed.Top;
                    base.WndProc(ref m);
                    var p = Marshal.PtrToStructure<Native.NcCalcSizeParams>(m.LParam);
                    p.Proposed.Top = Native.IsZoomed(Handle) ? proposedTop + FrameThickness((uint)DeviceDpi).Y : proposedTop;
                    Marshal.StructureToPtr(p, m.LParam, false);
                    m.Result = 0;
                    return;
                }
                case Native.WM_GETMINMAXINFO:
                {
                    base.WndProc(ref m);
                    var info = Marshal.PtrToStructure<Native.MinMaxInfo>(m.LParam);
                    var minimum = OuterSizeFor(MinimumClientPixels(), (uint)DeviceDpi);
                    info.MinTrackSize = new Native.Point { X = minimum.Width, Y = minimum.Height };
                    Marshal.StructureToPtr(info, m.LParam, false);
                    return;
                }
                case 0x0084 when _loading.Visible && !_loading.IsDisposed: // WM_NCHITTEST: the loading view has no page header, so its top band moves the window
                {
                    base.WndProc(ref m);
                    if ((int)m.Result == 1 /* HTCLIENT */ && WindowState == FormWindowState.Normal)
                    {
                        var at = (long)m.LParam;
                        var point = PointToClient(new Point((short)(at & 0xFFFF), (short)((at >> 16) & 0xFFFF)));
                        if (point.Y >= 0 && point.Y < (int)Math.Round(LoadingDragBand * DeviceDpi / 96.0)) m.Result = 2 /* HTCAPTION */;
                    }
                    return;
                }
            }
        }
        base.WndProc(ref m);
    }

    private Size MinimumClientPixels()
    {
        var scale = DeviceDpi / 96.0;
        return new Size((int)Math.Round(WindowPlacement.MinimumClient.Width * scale), (int)Math.Round(WindowPlacement.MinimumClient.Height * scale));
    }

    /// <summary>With the monitor named in <c>KLARIX_DEV_MONITOR</c> (or autostart) the window opens without taking the focus.</summary>
    protected override bool ShowWithoutActivation => DevMonitor.Active || _options.Autostart;

    /// <summary>A test run of the real program (<c>KLARIX_TEST_WINDOW=inactive</c>): the window can never be activated and has no taskbar button.</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle = DevMonitor.InactiveExStyle(cp.ExStyle, DevMonitor.TestWindowInactive, DevMonitor.TestTaskbarButton);
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Chrome.ApplyWindowIcons(this);
        ApplyFrameColours(_palette.IsDark, _palette.TopBarBorder);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Chrome.ApplyWindowIcons(this);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState != FormWindowState.Minimized) _wasMaximized = WindowState == FormWindowState.Maximized;
        PostWindowState();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        PostWindowState();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        PostWindowState();
    }

    private void ApplyFrameColours(bool dark, Color border)
    {
        if (!IsHandleCreated) return;
        Native.UseDarkTitleBar(Handle, dark);
        // DWMWA_BORDER_COLOR wants a COLORREF 0x00BBGGRR
        var colorRef = border.R | (border.G << 8) | (border.B << 16);
        Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // Before the page has reported a theme, the frame follows Windows' app mode live
        if (_settings.Theme is null && e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color && IsHandleCreated)
        {
            BeginInvoke(() => ApplyFrameColours(Palette.WindowsUsesDarkApps(), Palette.For(null).TopBarBorder));
        }
    }

    /// <summary>True once the program is closing; read from the pipe thread, so the field is volatile.</summary>
    public bool ShutdownStarted => _shutdownStarted;

    /// <summary>Brings the window to the front (a second start of the program asked for it); restores it when minimised.</summary>
    public void ShowAndActivate()
    {
        if (IsDisposed || _shutdownStarted) return;
        if (!Visible) Show();
        // A development/test run on a chosen monitor never takes the focus: setting WindowState would activate the
        // window, so it is restored natively without activation there.
        if (WindowState == FormWindowState.Minimized)
        {
            if (DevMonitor.Active) Native.ShowWindow(Handle, Native.SwShowNoActivate);
            else WindowState = _wasMaximized ? FormWindowState.Maximized : FormWindowState.Normal;
        }
        if (DevMonitor.Active) return;
        Activate();
        Native.SetForegroundWindow(Handle);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Chrome.ApplyWindowIcons(this);
        // The window's DPI is known now (it follows the monitor it opened on): fit it onto the chosen monitor
        if (DevMonitor.Active) DevMonitor.Center(this);
        _startTask = RunStartAsync();
    }

    // ---- start --------------------------------------------------------------------------------------------------------------------

    private async Task RunStartAsync()
    {
        var phase = Phase.Server;
        try
        {
            EnsureWebViewRuntime();

            var progress = new Progress<StartStage>(stage => _loading.Status = Texts.StageText(stage));
            _server = await _launcher.StartAsync(progress, _cts.Token);
            _server.StoppedUnexpectedly += OnServerStoppedUnexpectedly;

            phase = Phase.Ui;
            _loading.Status = Texts.LoadingUi;
            await OpenWebViewAsync(_server);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            // The window was closed while starting
        }
        catch (HostException ex)
        {
            Fail(ex.ErrorCode, ex.InnerException is null ? ex.Message : $"{ex.Message}{Environment.NewLine}{ex.InnerException}");
        }
        catch (Exception ex)
        {
            Fail(phase == Phase.Server ? HostErrorCode.ServerStartFailed : HostErrorCode.UiNotLoaded, ex.ToString());
        }
    }

    private enum Phase { Server, Ui }

    /// <summary>Shows the error in the program's own dialog, then closes the program (the start did not work).</summary>
    private void Fail(HostErrorCode code, string detail)
    {
        _exitCode = 1;
        if (IsDisposed || !IsHandleCreated) return;
        Dialogs.ShowError(this, code, detail, ActionFor(code));
        RequestClose();
    }

    /// <summary>The one extra button of an error: named after what it does.</summary>
    private DialogAction? ActionFor(HostErrorCode code) => code switch
    {
        HostErrorCode.WebViewMissing => new DialogAction(Texts.OpenDownloadPage, () => Dialogs.OpenInBrowser(DownloadPage)),
        HostErrorCode.DataFolderNotWritable or HostErrorCode.SecretsUnreadable => new DialogAction(Texts.OpenDataFolder, () => _host.Open(DesktopTarget.DataFolder)),
        HostErrorCode.ServerStartFailed or HostErrorCode.UiNotLoaded or HostErrorCode.ServerStopped => new DialogAction(Texts.OpenLogFolder, () => _host.Open(DesktopTarget.LogFolder)),
        _ => null,
    };

    private void OnServerStoppedUnexpectedly()
    {
        if (IsDisposed || _shutdownStarted || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            if (_shutdownStarted) return;
            Fail(HostErrorCode.ServerStopped, string.Empty);
        });
    }

    private void OnCloseForUpdateRequested()
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            if (_shutdownStarted) return;
            _applyUpdate = true;
            DesktopLog.Info("Update bereit: das Programm wird für die Installation beendet.");
            Close();
        });
    }

    /// <summary>The window needs Microsoft's WebView2 Runtime; without it the user is told what to do (never a system message box).</summary>
    private static void EnsureWebViewRuntime()
    {
        try
        {
            DesktopLog.Info($"WebView2 Runtime {CoreWebView2Environment.GetAvailableBrowserVersionString()}.");
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            throw new HostException(HostErrorCode.WebViewMissing, ex.Message, ex);
        }
    }

    private async Task OpenWebViewAsync(IProgramServer server)
    {
        _ownOrigin = server.WindowOrigin;
        var environment = await CoreWebView2Environment.CreateAsync(null, _paths.WebViewDirectory);
        // The web view is visible from the start, behind the loading view (added first, so it is in front): a hidden web view makes the page
        // "hidden" for the browser, which then runs no animation frames and paints nothing, so the page's first paint (what shell.ready waits
        // for) would only happen after the loading view is gone. Covered by a sibling control it still renders (Chromium does not treat it as occluded).
        _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = _palette.Page, Visible = true, Name = "web" };
        Controls.Add(_web);
        await _web.EnsureCoreWebView2Async(environment);
        var core = _web.CoreWebView2;
        Configure(core);

        // The per-run secret as a cookie, before the very first request: the server answers the API only with it
        var cookie = core.CookieManager.CreateCookie(DesktopCookie.Name, server.Token, "127.0.0.1", "/");
        cookie.IsHttpOnly = true;
        cookie.IsSecure = false;
        cookie.SameSite = CoreWebView2CookieSameSiteKind.Strict;
        core.CookieManager.AddOrUpdateCookie(cookie);

        var loaded = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e) => loaded.TrySetResult(e);
        core.NavigationCompleted += OnCompleted;
        core.Navigate(_ownOrigin.AbsoluteUri);
        var finished = await Task.WhenAny(loaded.Task, Task.Delay(TimeSpan.FromSeconds(30), _cts.Token));
        core.NavigationCompleted -= OnCompleted;
        _cts.Token.ThrowIfCancellationRequested();
        if (finished != loaded.Task) throw new HostException(HostErrorCode.UiNotLoaded, $"{_ownOrigin.AbsoluteUri} wurde nicht innerhalb von 30 Sekunden geladen.");
        var result = await loaded.Task;
        if (!result.IsSuccess) throw new HostException(HostErrorCode.UiNotLoaded, $"{_ownOrigin.AbsoluteUri} konnte nicht geladen werden ({result.WebErrorStatus}).");
        if (result.HttpStatusCode >= 400) throw new HostException(HostErrorCode.UiNotLoaded, $"{_ownOrigin.AbsoluteUri} antwortet mit HTTP {result.HttpStatusCode}.");

        // The page has to say it is up: a blank or crashed page must not leave a loading view that never ends
        var ready = await Task.WhenAny(_pageReady.Task, Task.Delay(ReadyTimeout, _cts.Token));
        _cts.Token.ThrowIfCancellationRequested();
        if (ready != _pageReady.Task)
        {
            throw new HostException(HostErrorCode.UiNotLoaded, $"Die Seite hat shell.ready nicht innerhalb von {ReadyTimeout.TotalSeconds:0} Sekunden gemeldet ({_ownOrigin.AbsoluteUri}, WebView2 {environment.BrowserVersionString}).");
        }
        DesktopLog.Info($"Oberfläche geladen ({_ownOrigin.AbsoluteUri}, WebView2 {environment.BrowserVersionString}).");
    }

    /// <summary>The page said <c>shell.ready</c>: uncover it (hide the loading view), tell the page where the window stands, tell the backend.</summary>
    private void OnShellReady()
    {
        if (_pageReady.Task.IsCompleted || _web is null) return;
        _web.Visible = true;
        _loading.Visible = false;
        _pageReady.TrySetResult();
        PostWindowState();
        _host.NotifyWindowShown();
        // Only now (the page has said it is up) the backend may start its first update check; it is not awaited
        _server?.NotifyWindowShown();
    }

    // ---- WebView2 -----------------------------------------------------------------------------------------------------------------

    private void Configure(CoreWebView2 core)
    {
        var settings = core.Settings;
        // Dev tools, F12 and the browser's shortcuts only in a development run
        settings.AreDevToolsEnabled = _options.Dev;
        settings.AreBrowserAcceleratorKeysEnabled = _options.Dev;
        settings.IsStatusBarEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        // Host objects stay off; the page and the host talk only through the versioned web messages of contract 3.3 (checked in OnWebMessage)
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = true;
        // The page's header is the title bar: the regions marked app-region: drag become the window's caption (must be set before the first navigation)
        settings.IsNonClientRegionSupportEnabled = IntegratedTitleBar;
        // Zoom (Ctrl + wheel / Ctrl + plus) stays available on purpose: readability matters more than a fixed scale

        core.WebMessageReceived += OnWebMessage;
        core.NavigationStarting += (_, e) =>
        {
            if (_ownOrigin is null) return;
            switch (NavigationPolicy.Decide(e.Uri, _ownOrigin, userInitiated: e.IsUserInitiated))
            {
                case NavigationDecision.Allow:
                    return;
                case NavigationDecision.OpenExternally:
                    e.Cancel = true;
                    Dialogs.OpenInBrowser(e.Uri);
                    return;
                default:
                    e.Cancel = true;
                    DesktopLog.Warn($"Navigation blockiert: {e.Uri}");
                    return;
            }
        };
        core.FrameNavigationStarting += (_, e) =>
        {
            if (_ownOrigin is not null && NavigationPolicy.Decide(e.Uri, _ownOrigin) != NavigationDecision.Allow)
            {
                e.Cancel = true;
                DesktopLog.Warn($"Frame-Navigation blockiert: {e.Uri}");
            }
        };
        core.NewWindowRequested += (_, e) =>
        {
            // Never a second window: external web links and the manual go to the default browser, everything else is dropped
            e.Handled = true;
            if (_ownOrigin is null) return;
            switch (NavigationPolicy.Decide(e.Uri, _ownOrigin, newWindow: true, userInitiated: e.IsUserInitiated))
            {
                case NavigationDecision.OpenExternally:
                    Dialogs.OpenInBrowser(e.Uri);
                    break;
                default:
                    DesktopLog.Warn($"Neues Fenster blockiert: {e.Uri}");
                    break;
            }
        };
        // mailto:, ms-settings: and other app protocols never start another program from the page
        core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        // No camera, microphone, location, notifications ...: the app needs none of them
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        // No downloads in 2.5: nothing in the app saves a file through the browser (contract 3.4)
        core.DownloadStarting += (_, e) =>
        {
            e.Cancel = true;
            DesktopLog.Warn($"Download blockiert: {e.DownloadOperation.Uri}");
        };

        core.ProcessFailed += (_, e) =>
        {
            var kind = e.ProcessFailedKind;
            var reason = e.Reason;
            BeginInvoke(() =>
            {
                // Only the browser process ending is fatal; the page's render process is reloaded (bounded); the rest recovers by itself
                switch (_processFailures.Decide(kind, DateTime.UtcNow))
                {
                    case ProcessFailureAction.Reload:
                        DesktopLog.Warn($"WebView2-Prozess {kind} ({reason}) beendet, die Seite wird neu geladen.");
                        core.Reload();
                        break;
                    case ProcessFailureAction.Fatal:
                        DesktopLog.Error($"WebView2-Prozess {kind} ({reason}) beendet, nicht behebbar.");
                        if (!_shutdownStarted) Fail(HostErrorCode.WebViewProcessFailed, $"{kind}: {reason}");
                        break;
                    default:
                        DesktopLog.Warn($"WebView2-Prozess {kind} ({reason}) beendet, WebView2 startet ihn selbst neu.");
                        break;
                }
            });
        };

        if (!_options.Dev)
        {
            // The browser's own menu (back, reload, save as, print ...) makes no sense in a program: only the editing entries stay
            core.ContextMenuRequested += (_, e) =>
            {
                var items = e.MenuItems;
                for (var i = items.Count - 1; i >= 0; i--)
                {
                    if (items[i].Kind != CoreWebView2ContextMenuItemKind.Separator && !EditMenuItems.Contains(items[i].Name)) items.RemoveAt(i);
                }
                for (var i = items.Count - 1; i >= 0; i--)
                {
                    var isSeparator = items[i].Kind == CoreWebView2ContextMenuItemKind.Separator;
                    if (isSeparator && (i == 0 || i == items.Count - 1 || items[i - 1].Kind == CoreWebView2ContextMenuItemKind.Separator)) items.RemoveAt(i);
                }
                if (items.Count == 0) e.Handled = true;
            };
        }
    }

    // ---- messages page <-> host -----------------------------------------------------------------------------------------------------

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_ownOrigin is null) return;
        var message = ShellMessages.Parse(e.Source, e.WebMessageAsJson, _ownOrigin, out var reason);
        if (message is null)
        {
            // Dropped, and logged once per reason: a page that keeps sending garbage must not fill the log
            if (!_dropped.Contains(reason!))
            {
                _dropped.Add(reason!);
                DesktopLog.Warn($"Nachricht der Seite verworfen ({reason}).");
            }
            return;
        }
        switch (message.Kind)
        {
            case ShellKind.Ready:
                OnShellReady();
                break;
            case ShellKind.Minimize:
                WindowState = FormWindowState.Minimized;
                break;
            case ShellKind.ToggleMaximize:
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                break;
            case ShellKind.Close:
                Close();
                break;
            case ShellKind.Appearance:
                ApplyAppearance(message);
                break;
        }
    }

    private void ApplyAppearance(ShellMessage message)
    {
        var changed = message.Theme != _settings.Theme || message.Language != _settings.Language;
        _settings = _settings with { Theme = message.Theme, Language = message.Language };
        _palette = Palette.For(message.Theme);
        Texts.Language = message.Language!;
        Dialogs.Theme = message.Theme;
        BackColor = ColorTranslator.FromHtml(message.TopBar!);
        ApplyFrameColours(_palette.IsDark, ColorTranslator.FromHtml(message.Border!));
        _loading.ApplyPalette(_palette);
        if (changed) _settings.Save(_paths.ProgramSettingsFile);
    }

    private void PostWindowState()
    {
        if (_web?.CoreWebView2 is null || !_pageReady.Task.IsCompleted) return;
        try
        {
            _web.CoreWebView2.PostWebMessageAsJson(ShellMessages.WindowState(WindowState == FormWindowState.Maximized, ActiveForm == this));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or COMException)
        {
            // The page is gone (closing): nothing to tell
        }
    }

    // ---- close --------------------------------------------------------------------------------------------------------------------

    /// <summary>Closes the window the normal way (so the server is stopped first) - callable from anywhere on the UI thread.</summary>
    private void RequestClose() => BeginInvoke(Close);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_canClose)
        {
            base.OnFormClosing(e);
            return;
        }
        SaveWindowState();
        if (ClosePolicy.BoundedWait(e.CloseReason) is { } limit)
        {
            // Windows is shutting down or the task manager ends the program: no holding the window open, only a short bounded wait
            _shutdownStarted = true;
            _cts.Cancel();
            StopServerWithin(limit);
            _canClose = true;
            base.OnFormClosing(e);
            return;
        }
        // The server has to stop first (its shutdown work): hold the window open, show that, close when it is done
        e.Cancel = true;
        if (_shutdownStarted) return;
        _shutdownStarted = true;
        _ = ShutdownAsync();
    }

    private void StopServerWithin(TimeSpan limit)
    {
        if (_server is null) return;
        try
        {
            // Task.Run: the stop must not need the UI thread, which is blocked here
            var server = _server;
            if (!Task.Run(() => server.StopAsync()).Wait(limit)) DesktopLog.Warn($"Server beim Herunterfahren von Windows nicht innerhalb von {limit.TotalSeconds} Sekunden beendet.");
        }
        catch (AggregateException ex)
        {
            DesktopLog.Error($"Server konnte beim Herunterfahren nicht sauber beendet werden: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    private async Task ShutdownAsync()
    {
        try
        {
            _loading.Status = _applyUpdate ? Texts.Updating : Texts.Stopping;
            _loading.Visible = true;
            _loading.BringToFront();
            if (_web is not null) _web.Visible = false;

            _cts.Cancel();
            if (_startTask is not null)
            {
                try { await _startTask; }
                catch (Exception ex) { DesktopLog.Warn($"Start wurde beim Beenden abgebrochen: {ex.Message}"); }
            }
            if (_server is not null)
            {
                try { await _server.StopAsync(); }
                catch (Exception ex) { DesktopLog.Error($"Server konnte nicht sauber beendet werden: {ex}"); }
            }
            _web?.Dispose();
        }
        finally
        {
            ApplyPreparedUpdate();
            _canClose = true;
            Close();
        }
    }

    /// <summary>After the server has stopped (nothing holds the program files any more); a failure leaves the installed version as it is and says so.</summary>
    private void ApplyPreparedUpdate()
    {
        // The restart button asked for it, or "Beim Beenden installieren" booked it for this close
        if (!_applyUpdate && !_host.ApplyUpdateOnExit) return;
        try
        {
            if (_host.ApplyPreparedUpdate(restart: _applyUpdate))
            {
                DesktopLog.Info(_applyUpdate
                    ? "Das Update wird nach dem Beenden installiert, danach startet das Programm neu."
                    : "Das vorgemerkte Update wird nach dem Beenden installiert.");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _exitCode = 1;
            Dialogs.ShowError(this, HostErrorCode.UpdateNotStarted, ex.ToString());
        }
    }

    private void SaveWindowState()
    {
        // A run on a chosen development monitor must not overwrite the position the user really works with
        if (DevMonitor.Active) return;
        try
        {
            var normal = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (normal.Width <= 0 || normal.Height <= 0) return;
            new StoredWindow(normal.X, normal.Y, normal.Width, normal.Height, _wasMaximized).Save(_paths.WindowStateFile);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            DesktopLog.Warn($"Fensterposition nicht gespeichert: {ex.Message}");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _host.CloseForUpdateRequested -= OnCloseForUpdateRequested;
            _cts.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>The per-run cookie of the window guard (contract 2.2).</summary>
internal static class DesktopCookie
{
    public const string Name = "klarix_desktop";
}
