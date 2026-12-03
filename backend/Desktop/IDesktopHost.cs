namespace Klarix.Api.Desktop;

// What the in-process server asks of the Windows program that hosts it: moving update bits, the "start with Windows"
// entry and opening folders in Explorer. Implemented by the program; the backend never touches the registry, Explorer or
// the installer itself. Every member may be called from any thread.
public interface IDesktopHost
{
    // Whether this copy can update itself (an installed copy) and, if not, why.
    DesktopUpdateSupport UpdateSupport { get; }

    // Downloads and verifies exactly the package of `target`; throws on failure (the caller maps the error).
    Task PrepareUpdateAsync(DesktopUpdateTarget target, IProgress<DesktopDownloadProgress> progress, CancellationToken ct);

    // Closes the program normally, applies the prepared update after the server stopped and restarts.
    void CloseAndApplyUpdate();

    // Applies the prepared update on the next normal close, without a restart.
    void SetApplyUpdateOnExit(bool on);

    AutostartState GetAutostart();

    // Writes or removes the "start with Windows" entry. Never overrides a block set in the Windows settings.
    void SetAutostart(bool enabled);

    void Open(DesktopTarget target);
}

public enum DesktopUpdateSupport
{
    Supported,
    // A development build: never updates.
    Dev,
    // A copy that was not installed with the setup (e.g. started from a build folder).
    NotInstalled,
}

public enum DesktopTarget
{
    DataFolder,
    LogFolder,
    BackupFolder,
    WindowsStartupSettings,
}

// Enabled: the program's own entry exists. BlockedByWindows: the user switched that entry off in the Windows settings.
public sealed record AutostartState(bool Enabled, bool BlockedByWindows);

public sealed record DesktopUpdateTarget(string Tag, string PackageChannel, string PackVersion);

public sealed record DesktopDownloadProgress(int Percent, bool Verifying);
