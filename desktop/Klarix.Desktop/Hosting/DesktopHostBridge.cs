using System.Diagnostics;
using Klarix.Api.Desktop;
using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// What the backend asks of the host (<see cref="IDesktopHost"/>): autostart, opening folders and the update packages. The window and the
/// server never talk to each other directly; this object is the whole seam.
/// <para>
/// Updates: the backend decides and asks; <see cref="IUpdateInstaller"/> (Velopack) moves the bits. <see cref="PrepareUpdateAsync"/> downloads
/// and verifies one package. <see cref="CloseAndApplyUpdate"/> only asks the window to close the normal way and returns at once (the request
/// that called it must be able to finish, or the server could not stop); the window stops the server and then calls
/// <see cref="ApplyPreparedUpdate"/>, which starts Velopack's updater. <see cref="SetApplyUpdateOnExit"/> is a flag that the window reads at
/// the next normal close. A copy that was not installed (a development run, a build folder) reports that it cannot update itself.
/// </para>
/// </summary>
internal sealed class DesktopHostBridge(DesktopPaths paths, InstallState install, Autostart autostart, bool developmentRun, IUpdateInstaller? updates = null) : IDesktopHost
{
    private int _applyOnExit;

    public DesktopPaths Paths { get; } = paths;

    public InstallState Install { get; } = install;

    public bool DevelopmentRun { get; } = developmentRun;

    // ---- autostart ----

    public AutostartState GetAutostart() => autostart.GetState();

    public bool CanEnableAutostart => autostart.CanBeEnabled;

    /// <summary>Writes or removes the entry. A copy that was not installed cannot switch it on (the caller maps the exception to <c>desktop.action_failed</c>).</summary>
    public void SetAutostart(bool enabled) => autostart.Set(enabled);

    // ---- open ----

    public void Open(DesktopTarget target)
    {
        var (what, argument) = target switch
        {
            DesktopTarget.DataFolder => ("Datenordner", Paths.DataDirectory),
            DesktopTarget.LogFolder => ("Protokolle", Paths.LogDirectory),
            DesktopTarget.BackupFolder => ("Sicherungen", Paths.BackupDirectory),
            DesktopTarget.WindowsStartupSettings => ("Windows-Einstellungen Autostart", "ms-settings:startupapps"),
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };
        if (DevMonitor.TestWindowInactive)
        {
            // A test run never starts another program or window
            DesktopLog.Info($"Geöffnet (Test): {what} ({argument})");
            return;
        }
        if (target != DesktopTarget.WindowsStartupSettings) Directory.CreateDirectory(argument);
        Process.Start(new ProcessStartInfo(argument) { UseShellExecute = true })?.Dispose();
    }

    // ---- window lifecycle (called by MainWindow) ----

    /// <summary>
    /// The page reported <c>shell.ready</c>. The window tells the backend itself (<see cref="IProgramServer.NotifyWindowShown"/>), which starts
    /// the first update check of the schedule (contract 4.4); the host only writes the line.
    /// </summary>
    public void NotifyWindowShown() => DesktopLog.Info("Fenster gezeigt.");

    // ---- updates ----

    /// <summary>Read at every state request. Only an installed copy that is not a development run can update itself.</summary>
    public DesktopUpdateSupport UpdateSupport =>
        DevelopmentRun ? DesktopUpdateSupport.Dev
        : Install.IsInstalled && updates is not null ? DesktopUpdateSupport.Supported
        : DesktopUpdateSupport.NotInstalled;

    /// <summary>Downloads and verifies exactly the package of <paramref name="target"/>; cancellable and idempotent (see <see cref="IUpdateInstaller.PrepareAsync"/>).</summary>
    public Task PrepareUpdateAsync(DesktopUpdateTarget target, IProgress<DesktopDownloadProgress> progress, CancellationToken ct)
    {
        if (UpdateSupport != DesktopUpdateSupport.Supported || updates is null)
            throw new DesktopUpdateException(DesktopUpdateFailure.DownloadFailed, "Diese Kopie des Programms kann sich nicht selbst aktualisieren.");
        return updates.PrepareAsync(target, progress, ct);
    }

    /// <summary>Raised when the window should close the normal way and then install and restart (restart button). The window subscribes.</summary>
    public event Action? CloseForUpdateRequested;

    /// <summary>
    /// Asks the window to close the normal way; the window stops the server, calls <see cref="ApplyPreparedUpdate"/> and ends the process,
    /// and Velopack's updater then replaces the program and starts it again. Returns at once. Throws (so the backend keeps the update bookable
    /// and says so) when nothing is prepared or no window listens.
    /// </summary>
    public void CloseAndApplyUpdate()
    {
        if (UpdateSupport != DesktopUpdateSupport.Supported || updates is not { HasPrepared: true })
            throw new InvalidOperationException("Es ist kein geladenes Update vorhanden, das installiert werden könnte.");
        var handler = CloseForUpdateRequested ?? throw new InvalidOperationException("Es gibt kein Fenster, das sich für das Update schließen könnte.");
        handler();
    }

    /// <summary>
    /// "Install on exit": the prepared update is applied on the next normal close, without a restart. Booking needs a prepared package; taking
    /// the booking back is always possible. The flag lives for this run of the program only.
    /// </summary>
    public void SetApplyUpdateOnExit(bool on)
    {
        if (on && (UpdateSupport != DesktopUpdateSupport.Supported || updates is not { HasPrepared: true }))
            throw new InvalidOperationException("Es ist kein geladenes Update vorhanden, das beim Beenden installiert werden könnte.");
        Interlocked.Exchange(ref _applyOnExit, on ? 1 : 0);
    }

    /// <summary>The window asks whether an update was booked for this close.</summary>
    public bool ApplyUpdateOnExit => Volatile.Read(ref _applyOnExit) == 1 && updates is { HasPrepared: true };

    /// <summary>
    /// Called by the window after the server has stopped, when nothing holds the program files any more: starts Velopack's updater for the
    /// prepared package (it waits for this process to end) and returns true; false = nothing was prepared. A failure throws and ends in
    /// <c>KLX-DESK-UPD-01</c>; the installed version stays as it is.
    /// </summary>
    public bool ApplyPreparedUpdate(bool restart) => updates?.ApplyPrepared(restart) ?? false;
}
