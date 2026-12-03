using System.Text.RegularExpressions;
using Klarix.Api.Desktop;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// The test source for updates (contract 4.2): <c>KLARIX_UPDATE_FEED</c> may name <c>http://127.0.0.1:&lt;port&gt;/</c> or an absolute local folder
/// instead of GitHub. Nothing else is accepted - never a remote address, a network share or a relative path - and a value that is not accepted
/// is ignored (GitHub stays) with one line in the log. The variable counts only in a test run or a development run (<see cref="TestRun"/>); a normal
/// run ignores it altogether, so a value left in the environment can never redirect the updates. The same value goes to the backend (its release list) and to the installer (the packages).
/// Layout of a test source: the release list at <c>/repos/&lt;owner&gt;/&lt;repo&gt;/releases?per_page=30</c> (a server only) and, per release,
/// <c>&lt;source&gt;/&lt;tag&gt;/releases.&lt;channel&gt;.json</c> with its package next to it (a server or a folder).
/// </summary>
internal static partial class UpdateFeed
{
    public const string Variable = "KLARIX_UPDATE_FEED";

    /// <param name="Source">The accepted source (<c>http://127.0.0.1:port/</c> or a <c>file:///</c> folder address), or null for GitHub.</param>
    /// <param name="Ignored">Why a given value was not accepted (for the log); null when nothing was given or it was accepted.</param>
    internal sealed record Choice(Uri? Source, string? Ignored);

    /// <summary>The variable of this process, honoured only where <paramref name="allowed"/> (a test run or a development run, see <see cref="TestRun"/>).</summary>
    public static Choice FromEnvironment(bool allowed) => Gate(Environment.GetEnvironmentVariable(Variable), allowed, Directory.Exists);

    /// <summary>
    /// A normal run never takes a test source: a value left in the environment by an old test session would let whoever answers on that loopback
    /// port (or owns that folder) hand the program its own update packages. The value is ignored with a line in the log, GitHub stays.
    /// </summary>
    public static Choice Gate(string? raw, bool allowed, Func<string, bool> isDirectory) =>
        string.IsNullOrWhiteSpace(raw) || allowed ? Choose(raw, isDirectory) : new Choice(null, "sie gilt nur in einem Testlauf oder in der Entwicklung");

    /// <summary><paramref name="isDirectory"/> is injected so the rules are testable without a file system.</summary>
    public static Choice Choose(string? raw, Func<string, bool> isDirectory)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new Choice(null, null);
        var value = raw.Trim();

        if (Loopback().Match(value) is { Success: true } loopback)
        {
            var port = int.Parse(loopback.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            return port is >= 1 and <= 65535
                ? Accepted(new Uri($"http://127.0.0.1:{port}/"))
                : new Choice(null, $"der Port {port} liegt nicht zwischen 1 und 65535");
        }
        if (AnyScheme().IsMatch(value)) return new Choice(null, "als Adresse ist nur http://127.0.0.1:<Port>/ erlaubt");

        // Two leading separators in any mix are a network path on Windows, "\??\" hands the rest to the object manager unchanged; both are refused
        // before the folder is looked at, because even looking at such a path can open a network connection
        if (NetworkPath().IsMatch(value)) return new Choice(null, "Netzwerkpfade sind nicht erlaubt");
        if (!Path.IsPathFullyQualified(value)) return new Choice(null, "der Pfad ist nicht absolut");
        var full = Path.GetFullPath(value);
        if (NetworkPath().IsMatch(full)) return new Choice(null, "Netzwerkpfade sind nicht erlaubt");
        if (!isDirectory(full)) return new Choice(null, "der Ordner existiert nicht");
        return Accepted(new Uri(full.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar));
    }

    // The backend validates the same rule at start; a value it would refuse must never get that far (the program would not start)
    private static Choice Accepted(Uri source) =>
        DesktopConfiguration.IsAllowedTestSource(source) ? new Choice(source, null) : new Choice(null, "die Adresse ist als Testquelle nicht zulässig");

    /// <summary>The log line for a choice: what is used, or why a given value was ignored; null when the variable was not set.</summary>
    public static string? LogLine(Choice choice) =>
        choice.Source is not null ? $"Testquelle für Updates aktiv ({Variable}): {(choice.Source.IsFile ? choice.Source.LocalPath : choice.Source.AbsoluteUri)}"
        : choice.Ignored is not null ? $"{Variable} wurde ignoriert: {choice.Ignored}. Updates kommen von GitHub."
        : null;

    [GeneratedRegex(@"\Ahttp://127\.0\.0\.1:(\d{1,5})/?\z")]
    private static partial Regex Loopback();

    [GeneratedRegex(@"\A[a-zA-Z][a-zA-Z0-9+.\-]*://")]
    private static partial Regex AnyScheme();

    [GeneratedRegex(@"\A[\\/]{2}|\A[\\/]\?\?[\\/]")]
    private static partial Regex NetworkPath();
}
