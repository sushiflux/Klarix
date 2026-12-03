namespace Klarix.Api.Desktop;

// GET /api/desktop
public sealed record DesktopInfoDto(DesktopProgramDto Program);

public sealed record DesktopProgramDto(
    string DataFolder,
    string LogFolder,
    string InstallationChannel,        // nightly | release
    DesktopAutostartDto Autostart,
    DesktopUpdatesSupportDto Updates);

public sealed record DesktopAutostartDto(bool Enabled, bool BlockedByWindows);

// UnsupportedReason: null when supported, else "dev" | "not-installed".
public sealed record DesktopUpdatesSupportDto(bool Supported, string? UnsupportedReason);

// PUT /api/desktop/autostart
public sealed record DesktopAutostartRequest(bool? Enabled);

// POST /api/desktop/open; Target: data | logs | backups | startup-settings
public sealed record DesktopOpenRequest(string? Target);

public static class DesktopTargets
{
    public static readonly IReadOnlyDictionary<string, DesktopTarget> ByName = new Dictionary<string, DesktopTarget>(StringComparer.Ordinal)
    {
        ["data"] = DesktopTarget.DataFolder,
        ["logs"] = DesktopTarget.LogFolder,
        ["backups"] = DesktopTarget.BackupFolder,
        ["startup-settings"] = DesktopTarget.WindowsStartupSettings,
    };

    public static string? UnsupportedReasonOf(DesktopUpdateSupport support) => support switch
    {
        DesktopUpdateSupport.Supported => null,
        DesktopUpdateSupport.Dev => "dev",
        _ => "not-installed",
    };
}
