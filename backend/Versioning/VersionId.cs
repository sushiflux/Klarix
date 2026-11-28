using System.Globalization;

namespace Klarix.Api.Versioning;

// Release channel of a build. Order = stability: a release outranks a beta, a beta outranks a
// nightly, which is how the update check compares builds of the same commit.
public enum BuildChannel { Dev = 0, Nightly = 1, Beta = 2, Release = 3 }

// A parsed version in the five-segment scheme vYear.Month.Commit[.Prompts.ChangedLines].
// Release versions only carry the first three segments. Four segments (the scheme before
// version.txt existed, Year.Month.Day.CommitOfDay) are accepted so old changelog headings still
// sort; they compare as Year.Month.<3rd>.<4th>, which keeps them below every current version.
public readonly record struct VersionId(int Year, int Month, int Commit, int Prompts, int Lines)
{
    // Accepts "v2026.11.12", "2026.11.12.13.557", "v2026.11.12.13.557 (β)", "v2026.11.12.13.557-beta".
    // Everything after the numeric part (channel symbol, tag suffix, platform list) is ignored here;
    // the channel is determined separately.
    public static bool TryParse(string? text, out VersionId id)
    {
        id = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        if (s[0] is 'v' or 'V') s = s[1..];

        var end = 0;
        while (end < s.Length && (char.IsAsciiDigit(s[end]) || s[end] == '.')) end++;
        var parts = s[..end].TrimEnd('.').Split('.');
        if (parts.Length is < 3 or > 5) return false;

        var n = new int[5];
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i]) || n[i] < 0)
                return false;
        if (n[0] < 2000 || n[1] is < 1 or > 12) return false;

        id = new VersionId(n[0], n[1], n[2], n[3], n[4]);
        return true;
    }

    // Order inside one changelog file or one channel: all five segments.
    public int CompareWithinChannel(VersionId other)
    {
        var c = Year.CompareTo(other.Year);
        if (c != 0) return c;
        c = Month.CompareTo(other.Month);
        if (c != 0) return c;
        c = Commit.CompareTo(other.Commit);
        if (c != 0) return c;
        c = Prompts.CompareTo(other.Prompts);
        return c != 0 ? c : Lines.CompareTo(other.Lines);
    }

    // Update-check order across channels (release/versionierung.md): same year and commit first,
    // then release above beta above nightly; the prompt and line counters only break ties
    // between builds of the same channel.
    public static int CompareForUpdate(VersionId a, BuildChannel ca, VersionId b, BuildChannel cb)
    {
        var c = a.Year.CompareTo(b.Year);
        if (c != 0) return c;
        c = a.Commit.CompareTo(b.Commit);
        if (c != 0) return c;
        c = ((int)ca).CompareTo((int)cb);
        if (c != 0) return c;
        c = a.Prompts.CompareTo(b.Prompts);
        return c != 0 ? c : a.Lines.CompareTo(b.Lines);
    }

    public string ToRelease() => $"v{Year}.{Month}.{Commit}";
    public string ToFive() => $"v{Year}.{Month}.{Commit}.{Prompts}.{Lines}";
}
