using System.Text.RegularExpressions;

namespace Klarix.Api.Versioning;

// The one place that knows which version is running (skill release/versionierung.md): reads
// version.txt next to the binaries (copied there by the csproj for every build and publish) and
// formats the readable form. Nothing else assembles a version string by hand.
//
// version.txt: line 1 "vYear.Month.Commit", line 2 the five-segment id "vYear.Month.Commit.Prompts.Lines".
// The channel comes from KLARIX_CHANNEL (nightly | beta | release, set by CI). An absent or unknown
// value, or the Development environment, means a dev build: it shows "</>" and never checks for updates.
// The dev marker is computed here at run time and never written into version.txt.
public sealed partial class VersionService
{
    public const string FileName = "version.txt";

    public const string ChannelVariable = "KLARIX_CHANNEL";

    // Name the variable had before the product rename. Images and installers of the new name only set
    // KLARIX_CHANNEL, but an operator's own environment or an older installer may still provide this one.
    // It is read only when the new one is absent or empty. Remove with the other Legacy* fallbacks.
    public const string LegacyChannelVariable = "FLUXO_CHANNEL";

    private readonly IHostEnvironment _env;
    private readonly string _channelSetting;

    public VersionService(IHostEnvironment env, IConfiguration config, ILogger<VersionService> logger)
    {
        _env = env;
        var channelVariable = string.IsNullOrWhiteSpace(config[ChannelVariable]) ? LegacyChannelVariable : ChannelVariable;
        _channelSetting = (config[channelVariable] ?? "").Trim().ToLowerInvariant();
        if (_channelSetting is not ("" or "dev" or "nightly" or "beta" or "release"))
            logger.LogWarning("{Variable} hat den unbekannten Wert „{Value}“; erlaubt sind nightly, beta und release. Der Build gilt als Dev-Build.", channelVariable, _channelSetting);

        var path = Path.Combine(AppContext.BaseDirectory, FileName);
        if (TryRead(path, out var release, out var five))
        {
            Release   = release;
            Five      = five;
            FileFound = true;
        }
        else
        {
            logger.LogWarning("{File} fehlt oder ist ungültig ({Path}). Die Version wird als v0.0.0 angezeigt.", FileName, path);
            Release = "v0.0.0";
            Five    = "v0.0.0.0.0";
        }
        VersionId.TryParse(Five, out var parsed);
        Parsed = parsed;
    }

    public bool FileFound { get; }
    public string Release { get; }          // "v2026.11.12"
    public string Five { get; }             // "v2026.11.12.13.557"
    public VersionId Parsed { get; }

    public BuildChannel Channel =>
        _env.IsDevelopment() ? BuildChannel.Dev : _channelSetting switch
        {
            "nightly" => BuildChannel.Nightly,
            "beta"    => BuildChannel.Beta,
            "release" => BuildChannel.Release,
            _         => BuildChannel.Dev,
        };

    public bool IsDev => Channel == BuildChannel.Dev;

    // Version as it appears in the channel's changelog heading: a release entry carries the
    // three-segment version, nightly and beta entries the five-segment id.
    public string EntryVersion => Channel == BuildChannel.Release ? Release : Five;

    public string ChannelName => ChannelNameOf(Channel);
    public string? Symbol => SymbolOf(Channel);
    public string Display => Format(Five, Channel);

    public static string ChannelNameOf(BuildChannel c) => c switch
    {
        BuildChannel.Nightly => "nightly",
        BuildChannel.Beta    => "beta",
        BuildChannel.Release => "release",
        _                    => "dev",
    };

    public static BuildChannel? ParseChannel(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "nightly" => BuildChannel.Nightly,
        "beta"    => BuildChannel.Beta,
        "release" => BuildChannel.Release,
        "dev"     => BuildChannel.Dev,
        _         => null,
    };

    // α nightly, β beta, </> dev, none for a release.
    public static string? SymbolOf(BuildChannel c) => c switch
    {
        BuildChannel.Nightly => "α",
        BuildChannel.Beta    => "β",
        BuildChannel.Dev     => "</>",
        _                    => null,
    };

    // The readable form: all five segments plus the channel symbol in parentheses. A release has
    // no symbol, and never empty parentheses.
    public static string Format(string version, BuildChannel channel) =>
        SymbolOf(channel) is { } symbol ? $"{version} ({symbol})" : version;

    [GeneratedRegex(@"\Av?\d{4}\.\d{1,2}\.\d+\z")]
    private static partial Regex ReleaseLine();

    [GeneratedRegex(@"\Av?\d{4}\.\d{1,2}\.\d+\.\d+\.\d+\z")]
    private static partial Regex FiveLine();

    private static bool TryRead(string path, out string release, out string five)
    {
        release = five = "";
        try
        {
            if (!File.Exists(path)) return false;
            var lines = File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            if (lines.Length == 0 || !ReleaseLine().IsMatch(lines[0])) return false;
            release = lines[0].StartsWith('v') ? lines[0] : "v" + lines[0];
            // Without the second line (an old or hand-made file) the plain release version is shown.
            five = lines.Length > 1 && FiveLine().IsMatch(lines[1])
                ? (lines[1].StartsWith('v') ? lines[1] : "v" + lines[1])
                : release;
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
