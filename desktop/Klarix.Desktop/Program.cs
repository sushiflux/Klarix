using Klarix.Desktop.Hosting;
using Klarix.Desktop.Ui;
using Velopack;

namespace Klarix.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Velopack first (contract 3.8): the installer's hooks (install, update, uninstall) run here and end the process before anything else
        // starts. The AppUserModelID groups the window under the pinned shortcut with its icon. Off: a downloaded update never installs itself at
        // the next start; only the restart button or "install on exit" applies it. The uninstall hook takes the autostart entry with it.
        VelopackApp.Build()
            .SetAppUserModelId(Brand.AppUserModelId)
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => Autostart.RemoveEntry())
            .Run();

        // The server reads its files relative to the working directory: always the program's own folder, never wherever a shortcut or the autostart entry started it
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);

        var options = DesktopOptions.Parse(args, fromSourceTree: DesktopPaths.FindRepositoryRoot() is not null);
        if (options.Smoke) return Smoke.RunAsync().GetAwaiter().GetResult();

        ApplicationConfiguration.Initialize();

        // The data folder names its own instance: a copy on another data folder (a test run) never meets the installed program
        var dataOverride = DesktopPaths.DataDirectoryOverride();
        var paths = DesktopPaths.Resolve(options);
        // A second start asks the running copy to show itself; when that copy is still closing (or does not answer) it waits a bounded time for
        // the instance and then starts normally, so a quick close-and-reopen is not lost
        var (instance, handover) = SingleInstance.Handover(
            () => SingleInstance.TryAcquire(options.Dev, dataOverride),
            () => SingleInstance.SignalRunning(paths.InstanceFile),
            wait => SingleInstance.TryAcquire(options.Dev, dataOverride, wait));
        if (handover == SingleInstance.HandoverOutcome.StartUnguarded) instance = SingleInstance.Unguarded();
        if (instance is null) return 0;
        using var heldInstance = instance;

        // Before the first write, and the log is one: a refused folder stays exactly as it is. Without Init the lines below go nowhere; the dialog says everything.
        var refusal = DataFolderCheck.Run();
        if (refusal is null) DesktopLog.Init(paths.LogDirectory);
        if (handover == SingleInstance.HandoverOutcome.StartUnguarded) DesktopLog.Warn(SingleInstance.UnguardedLog);
        if (options.DevRefused) DesktopLog.Warn(DesktopOptions.DevRefusedLog);

        // A test run never opens a window on the main screen and never works on the real data folder: it shows nothing and says why in the log
        if (!DevMonitor.TestWindowHasPlace(out var noPlace))
        {
            DesktopLog.Error(noPlace);
            return 1;
        }
        if (DevMonitor.TestWindowInactive && DesktopPaths.IsInsideRealDataRoot(paths.DataDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
        {
            DesktopLog.Error($"Testlauf mit unaktivem Fenster, aber der Datenordner {paths.DataDirectory} liegt im echten Datenordner: KLARIX_DESKTOP_DATA_DIR auf einen eigenen Ordner setzen. Das Programm endet.");
            return 1;
        }

        // No remote debugging or other WebView2 override in a normal run: whatever the environment holds is taken out before the first WebView2 call
        if (WebViewOverrides.LogLine(WebViewOverrides.StripFromProcess(options.Dev)) is { } overridesLine) DesktopLog.Warn(overridesLine);

        var channel = DesktopVersion.Channel(options);
        var settings = ProgramSettings.Load(paths.ProgramSettingsFile);
        Texts.Language = Texts.Resolve(settings.Language);
        Dialogs.Theme = settings.Theme;
        Dialogs.Version = DesktopVersion.Readable(channel);

        // Nothing fails silently: an unexpected error in the UI is shown in the program's own dialog (complete, copyable) and logged
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Dialogs.ShowError(null, HostErrorCode.UnexpectedUiError, e.Exception.ToString());
        AppDomain.CurrentDomain.UnhandledException += (_, e) => DesktopLog.Error($"Unbehandelter Fehler: {e.ExceptionObject}");

        if (refusal is not null)
        {
            // Windows offers to change the rights of a folder it cannot open, so there is no button for an unreadable one
            var open = refusal.Found.Kind == DataFolderProtection.ForeignKind.Unreadable ? null : new DialogAction(Texts.OpenDataFolder, () => OpenFolder(paths.DataDirectory));
            Dialogs.ShowError(null, HostErrorCode.DataFolderNotOwn, refusal.Details, open, Texts.DataFolderFinding(refusal));
            return 1;
        }

        try
        {
            // Before anything of value is written or opened
            DataFolderProtection.Apply(paths);
            paths.EnsureWritable();
        }
        catch (HostException ex)
        {
            Dialogs.ShowError(null, ex.ErrorCode, ex.Message, new DialogAction(Texts.OpenDataFolder, () => OpenFolder(paths.DataDirectory)));
            return 1;
        }

        settings = settings.WithInstallationChannel(channel);
        settings.Save(paths.ProgramSettingsFile);
        DesktopLog.Info($"Programm startet ({Dialogs.Version}, Kanal {channel}, Installationskanal {settings.InstallationChannel}{(options.Dev ? ", Entwicklungsmodus" : string.Empty)}).");

        var install = InstallState.Detect();
        // A test source for updates (a local server or folder instead of GitHub): only in a test run or a development run, and then only in the strict shapes of UpdateFeed
        var feed = UpdateFeed.FromEnvironment(TestRun.AllowsTestPowers(options.Dev, TestRun.Active));
        if (UpdateFeed.LogLine(feed) is { } feedLine)
        {
            if (feed.Source is null) DesktopLog.Warn(feedLine);
            else DesktopLog.Info(feedLine);
        }
        var autostart = DevMonitor.TestWindowInactive
            ? new Autostart(new FileAutostartStore(paths.AutostartTestFile), () => Environment.ProcessPath)
            : new Autostart(new RegistryAutostartStore(), () => install.Executable);
        if (!DevMonitor.TestWindowInactive) autostart.RepairIfStale();
        // Only an installed copy can update itself: a development run, a build folder or a hand-unpacked copy gets no installer at all and
        // the backend reports "not supported" for it
        var installer = install.IsInstalled && !options.Dev ? new VelopackInstaller(Brand.RepositoryUrl, feed.Source) : null;
        var host = new DesktopHostBridge(paths, install, autostart, options.Dev, installer);

        var launcher = new KlarixServerLauncher(new ServerStartOptions(paths, options, channel, settings.InstallationChannel!, host, new DpapiProtector(), feed.Source));
        using var window = new MainWindow(options, paths, launcher, host, settings);
        instance.Listen(paths.InstanceFile, () =>
        {
            // Closing: say so, the second start then waits for this copy to end instead of relying on a window that never comes
            if (window.ShutdownStarted) return false;
            if (window.IsHandleCreated && !window.IsDisposed) window.BeginInvoke(window.ShowAndActivate);
            return true;
        });
        Application.Run(window);
        DesktopLog.Info("Programm beendet.");
        return window.ExitCode;
    }

    private static void OpenFolder(string folder)
    {
        if (DevMonitor.TestWindowInactive)
        {
            DesktopLog.Info($"Geöffnet (Test): {folder}");
            return;
        }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { DesktopLog.Warn($"Ordner konnte nicht geöffnet werden: {ex.Message}"); }
    }
}
