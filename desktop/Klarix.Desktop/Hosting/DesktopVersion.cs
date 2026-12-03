using System.Reflection;
using Klarix.Api.Versioning;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// The channel this build was made for and the version shown in error reports and logs. The channel is baked in as assembly metadata
/// (<c>KlarixChannel</c>, from <c>-p:KlarixChannel=nightly|release</c>); no metadata is a developer build. The readable version is the one the
/// server shows (<see cref="VersionService.Format"/>): a release prints three segments, every other channel the five-segment id and its sign.
/// </summary>
internal static class DesktopVersion
{
    public const string MetadataKey = "KlarixChannel";

    /// <summary><c>dev</c> in a development run or a build without metadata, else <c>nightly</c> or <c>release</c>.</summary>
    public static string Channel(DesktopOptions options) => options.Dev ? "dev" : ChannelOf(Assembly.GetExecutingAssembly());

    internal static string ChannelOf(Assembly assembly)
    {
        var value = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == MetadataKey)?.Value;
        return ParseChannel(value);
    }

    /// <summary>The channel from the metadata text; anything unknown or empty counts as a developer build (never a release by accident).</summary>
    internal static string ParseChannel(string? text)
    {
        var value = text?.Trim().ToLowerInvariant();
        return value is "nightly" or "release" ? value : "dev";
    }

    public static string Readable(string channel, string? baseDirectory = null)
    {
        var (release, five) = Read(baseDirectory ?? AppContext.BaseDirectory);
        var parsed = VersionService.ParseChannel(channel) ?? BuildChannel.Dev;
        return VersionService.Format(parsed == BuildChannel.Release ? release : five, parsed);
    }

    private static (string Release, string Five) Read(string baseDirectory)
    {
        try
        {
            var path = Path.Combine(baseDirectory, VersionService.FileName);
            if (!File.Exists(path) && DesktopPaths.FindRepositoryRoot() is { } root) path = Path.Combine(root, VersionService.FileName);
            if (File.Exists(path))
            {
                var lines = File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
                if (lines.Length > 0) return (lines[0], lines.Length > 1 ? lines[1] : lines[0]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Being rewritten right now: the fallback
        }
        return ("v0.0.0", "v0.0.0.0.0");
    }
}
