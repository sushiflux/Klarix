using Velopack.Locators;

namespace Klarix.Desktop.Hosting;

/// <summary>Whether this copy was installed by the setup program (Velopack's folder layout) - decides updates and "Start with Windows".</summary>
/// <param name="IsInstalled">Velopack knows an installed version for the running exe.</param>
/// <param name="Executable">The running Klarix.exe inside Velopack's <c>current</c> folder; null when not installed.</param>
/// <param name="Version">The installed version as Velopack reports it; null when not installed.</param>
internal sealed record InstallState(bool IsInstalled, string? Executable, string? Version)
{
    public static readonly InstallState NotInstalled = new(false, null, null);

    /// <summary>Call after <c>VelopackApp.Run()</c>. A copy run from the build output, from a source checkout or unpacked by hand is not installed.</summary>
    public static InstallState Detect()
    {
        try
        {
            var version = VelopackLocator.Current.CurrentlyInstalledVersion;
            var executable = Environment.ProcessPath;
            return version is null || executable is null ? NotInstalled : new InstallState(true, executable, version.ToString());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DesktopLog.Warn($"Die Installation konnte nicht erkannt werden: {ex.Message}");
            return NotInstalled;
        }
    }
}
