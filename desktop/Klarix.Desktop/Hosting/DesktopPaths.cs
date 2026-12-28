namespace Klarix.Desktop.Hosting;

/// <summary>
/// Where the program keeps its files (contract 2.5). Normal use: <c>%LOCALAPPDATA%\SushiFlux\Klarix</c>. Never
/// <c>%LOCALAPPDATA%\Klarix</c>: that is Velopack's install folder, which an uninstall deletes with everything in it. A development run
/// uses <c>.data/desktop</c> in the repository; tests and E2E name their own folder in <c>KLARIX_DESKTOP_DATA_DIR</c>, which also gives
/// that copy its own single-instance id and port file. Such a folder must be Klarix's alone (<see cref="DataFolderCheck"/>).
/// </summary>
internal sealed class DesktopPaths(string dataDirectory)
{
    public const string DataDirectoryVariable = "KLARIX_DESKTOP_DATA_DIR";

    public string DataDirectory { get; } = dataDirectory;

    /// <summary>Data protection keys and <c>klarix-secrets.dat</c> (backend and host).</summary>
    public string KeysDirectory => Path.Combine(DataDirectory, "keys");

    public string SecretsFile => Path.Combine(KeysDirectory, SecretsStore.FileName);

    /// <summary>The WebView2 user data folder (cookies, cache): the program's own profile, never the browser's.</summary>
    public string WebViewDirectory => Path.Combine(DataDirectory, "webview");

    public string LogDirectory => Path.Combine(DataDirectory, "logs");

    public string BackupDirectory => Path.Combine(DataDirectory, "backups");

    public string WindowStateFile => Path.Combine(DataDirectory, "window.json");

    public string PortFile => DesktopPort.FilePath(DataDirectory);

    /// <summary>Where a second start finds the running copy (see <see cref="SingleInstance"/>). One per Windows session: a program cannot show its window in another one.</summary>
    public string InstanceFile => Path.Combine(DataDirectory, $"instance-{System.Diagnostics.Process.GetCurrentProcess().SessionId}.json");

    public string ProgramSettingsFile => Path.Combine(DataDirectory, ProgramSettings.FileName);

    /// <summary>Stands in for the registry entry of "Start with Windows" in a test run (contract 3.10).</summary>
    public string AutostartTestFile => Path.Combine(DataDirectory, "autostart.test.json");

    /// <summary>The full path of the data folder <c>KLARIX_DESKTOP_DATA_DIR</c> names, or null when it is not set.</summary>
    public static string? DataDirectoryOverride() =>
        Environment.GetEnvironmentVariable(DataDirectoryVariable) is { } value && !string.IsNullOrWhiteSpace(value) ? Path.GetFullPath(value.Trim()) : null;

    /// <summary><c>%LOCALAPPDATA%\SushiFlux\Klarix</c> for the given local application data folder.</summary>
    public static string StandardDataDirectory(string localAppData) => Path.Combine(localAppData, Brand.Company, Brand.ProductName);

    /// <summary>The data folder of a development run in the given source checkout.</summary>
    public static string DevelopmentDataDirectory(string repositoryRoot) => Path.Combine(repositoryRoot, ".data", "desktop");

    public static DesktopPaths Resolve(DesktopOptions options)
    {
        if (DataDirectoryOverride() is { } fromEnvironment) return new DesktopPaths(fromEnvironment);
        if (options.Dev && FindRepositoryRoot() is { } root) return new DesktopPaths(DevelopmentDataDirectory(root));
        return new DesktopPaths(StandardDataDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
    }

    /// <summary>The folder with Klarix.slnx above the program, when it runs from a source checkout; null otherwise.</summary>
    public static string? FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Klarix.slnx"))) return dir.FullName;
        }
        return null;
    }

    /// <summary>
    /// A test run (inactive test window) must never touch the real data folder of the person who runs it. True when
    /// <paramref name="folder"/> is the standard data folder or lies inside <c>%LOCALAPPDATA%\SushiFlux</c>, also through a link or another spelling.
    /// </summary>
    public static bool IsInsideRealDataRoot(string folder, string localAppData)
    {
        var root = Path.Combine(localAppData, Brand.Company);
        if (IsInside(folder, root)) return true;
        try { return IsInside(DataFolderProtection.RealFolder(folder), DataFolderProtection.RealFolder(root)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsInside(string folder, string parent)
    {
        var root = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Creates the folder and proves it is writable. Throws <see cref="HostException"/> <c>KLX-DESK-DATA-01</c> when it is not.</summary>
    public void EnsureWritable()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var probe = Path.Combine(DataDirectory, $".write-test-{Environment.ProcessId}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new HostException(HostErrorCode.DataFolderNotWritable, $"{DataDirectory}: {ex.Message}", ex);
        }
    }
}
