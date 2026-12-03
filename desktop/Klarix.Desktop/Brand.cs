namespace Klarix.Desktop;

/// <summary>
/// Names the program needs at run time. branding/branding.json is the single source ("name", "publisher", "repository"); a unit test
/// compares these constants with it, so a rename can never leave the data folder or the single-instance id behind.
/// </summary>
internal static class Brand
{
    public const string ProductName = "Klarix";

    /// <summary>The publisher: the first part of the data folder (<c>%LOCALAPPDATA%\SushiFlux\Klarix</c>) and of the AppUserModelID.</summary>
    public const string Company = "SushiFlux";

    /// <summary>
    /// Groups the window under the pinned shortcut with its icon. Velopack's shortcut gets the same id from <c>vpk pack --aumid</c>
    /// (deploy/windows_desktop/build.ps1), the running process from <c>VelopackApp.SetAppUserModelId</c>.
    /// </summary>
    public const string AppUserModelId = Company + "." + ProductName;

    public const string RepositoryUrl = "https://github.com/sushiflux/Klarix";
}
