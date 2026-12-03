using System.Text.Json;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// <c>program.json</c> (contract 2.5): what the host itself needs before the page is up. The theme and the language are what the page last
/// reported (<c>shell.appearance</c>); they colour the loading view and the native dialogs of the next start. The installation channel
/// (<c>nightly</c> or <c>release</c>) is what the update check offers: set once from the channel the setup was built for and then kept, so
/// a nightly user who received a release package keeps getting nightlies.
/// </summary>
internal sealed record ProgramSettings(string? Theme = null, string? Language = null, string? InstallationChannel = null)
{
    public const string FileName = "program.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Missing, damaged or unusable values come back as null: the file is a convenience, never a reason to fail.</summary>
    public static ProgramSettings Load(string file)
    {
        try
        {
            if (!File.Exists(file)) return new ProgramSettings();
            var loaded = JsonSerializer.Deserialize<ProgramSettings>(File.ReadAllText(file), Json) ?? new ProgramSettings();
            return loaded with
            {
                Theme = loaded.Theme is "dark" or "light" ? loaded.Theme : null,
                Language = loaded.Language is "de" or "en" ? loaded.Language : null,
                InstallationChannel = loaded.InstallationChannel is "nightly" or "release" ? loaded.InstallationChannel : null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            DesktopLog.Warn($"{FileName} nicht lesbar ({ex.Message}) - Standardwerte.");
            return new ProgramSettings();
        }
    }

    public void Save(string file)
    {
        try
        {
            PrivateFile.WriteAtomic(file, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DesktopLog.Warn($"{FileName} konnte nicht gespeichert werden: {ex.Message}");
        }
    }

    /// <summary>
    /// The channel the update check offers for a build of <paramref name="buildChannel"/>: a release build offers releases, a nightly build
    /// and a developer build offer nightlies. Anything else counts as a nightly (the more careful guess is the one that finds more).
    /// </summary>
    public static string InstallationChannelFor(string buildChannel) => buildChannel == "release" ? "release" : "nightly";

    /// <summary>The settings with the installation channel filled in on the first start (an existing value is kept).</summary>
    public ProgramSettings WithInstallationChannel(string buildChannel) =>
        InstallationChannel is null ? this with { InstallationChannel = InstallationChannelFor(buildChannel) } : this;
}
