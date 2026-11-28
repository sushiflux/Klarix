using System.Text.RegularExpressions;

namespace Klarix.Api.Versioning;

// One bullet of a changelog entry. Category is the stable key of the badge (new, change, fix,
// security, removed, deprecated); Maintenance marks the general lines that have no bold category
// label ("- 🔧 Several small bugs fixed."), which never count as a reason to open "What's new".
public sealed record ChangelogLine(string Category, string Emoji, string Text, bool Maintenance);

// A product area (`### Dashboard`), or an admin label (`**Users**`). Name is empty for the
// ungrouped first entry of a file; IsGeneral marks `### General` / `### Allgemein`.
public sealed record ChangelogArea(string Name, bool IsGeneral, IReadOnlyList<ChangelogLine> Lines);

// What one entry says in one language. AdminAreas holds the "For admins" block.
public sealed record ChangelogContent(IReadOnlyList<ChangelogArea> Areas, IReadOnlyList<ChangelogArea> AdminAreas);

public sealed record ChangelogEntry(
    string Version,                                   // as written in the heading: "v2026.11.12" or "v2026.11.12.13.557"
    VersionId Id,
    string? Platforms,                                // text after " · " in the heading, if any
    IReadOnlyDictionary<string, ChangelogContent> ByLanguage);   // keys "en" and "de"

// Parses the customer changelog files (skill release/changelogs.md): bilingual, English section
// first (<a id="english">), then German (<a id="deutsch">); each entry is `## v<version>[ (α|β)][ · platforms]`,
// grouped by `### Area`, optionally followed by `### 🛠️ For admins` with bold area labels and
// closed by `### General`. The same format is read by the release notes script in CI.
public static partial class ChangelogParser
{
    [GeneratedRegex(@"^##\s+(v\d[\d.]*)(?:\s+\([^)]*\))?(?:\s+·\s+(.*?))?\s*$")]
    private static partial Regex EntryHeading();

    [GeneratedRegex(@"^\s*<a\s+id=""(english|deutsch)""\s*>\s*</a>\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex LanguageAnchor();

    [GeneratedRegex(@"^\*\*(.+?)\*\*\s*$")]
    private static partial Regex BoldLabel();

    // "- ✨ **New:** text" / "- 🔧 text" / "✨ **New:** text" (the ungrouped first entry).
    [GeneratedRegex(@"^(?:-\s+)?(?<emoji>✨|🔄|🔧|🔒|🗑️?|⚠️?)️?\s+(?:\*\*(?<label>[^*]+?):\*\*\s*)?(?<text>.+)$")]
    private static partial Regex Bullet();

    private static string CategoryOf(string emoji) => emoji.TrimEnd('️') switch
    {
        "✨"  => "new",
        "🔄" => "change",
        "🔧" => "fix",
        "🔒" => "security",
        "🗑"  => "removed",
        "⚠"  => "deprecated",
        _     => "change",
    };

    private sealed class Builder
    {
        public List<(string Name, bool General, List<ChangelogLine> Lines)> Areas { get; } = [];
        public List<(string Name, bool General, List<ChangelogLine> Lines)> Admin { get; } = [];
        public ChangelogContent Build() => new(
            Areas.Select(a => new ChangelogArea(a.Name, a.General, a.Lines)).ToList(),
            Admin.Select(a => new ChangelogArea(a.Name, a.General, a.Lines)).ToList());
    }

    public static List<ChangelogEntry> Parse(string text)
    {
        // Per language: version heading → builder. Entries are merged across languages by version.
        var perLanguage = new Dictionary<string, List<(string Version, string? Platforms, Builder Content)>>
        {
            ["en"] = [],
            ["de"] = [],
        };

        var language = "en";
        (string Version, string? Platforms, Builder Content)? entry = null;
        var inAdmin = false;
        List<ChangelogLine>? lines = null;
        int lastLineIndex = -1;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var trimmed = line.Trim();

            if (LanguageAnchor().Match(trimmed) is { Success: true } a)
            {
                language = a.Groups[1].Value.Equals("deutsch", StringComparison.OrdinalIgnoreCase) ? "de" : "en";
                entry = null; lines = null;
                continue;
            }

            if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                entry = null; lines = null; inAdmin = false;
                if (EntryHeading().Match(trimmed) is { Success: true } h && VersionId.TryParse(h.Groups[1].Value, out _))
                {
                    var created = (h.Groups[1].Value, h.Groups[2].Success ? h.Groups[2].Value : null, new Builder());
                    perLanguage[language].Add(created);
                    entry = created;
                }
                continue;   // "## English", "## Deutsch", "## vNEXT" and the like
            }

            if (entry is null) continue;

            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                var title = trimmed[4..].Trim();
                // The admin block is the one heading marked with the tools emoji (a product may name
                // it after its own admin role, the emoji stays).
                if (title.Contains("🛠", StringComparison.Ordinal))
                {
                    inAdmin = true;
                    lines = null;
                    continue;
                }
                inAdmin = false;
                var general = title.Equals("General", StringComparison.OrdinalIgnoreCase) ||
                              title.Equals("Allgemein", StringComparison.OrdinalIgnoreCase);
                lines = [];
                entry.Value.Content.Areas.Add((title, general, lines));
                lastLineIndex = -1;
                continue;
            }

            if (inAdmin && BoldLabel().Match(trimmed) is { Success: true } label && !trimmed.StartsWith("- ", StringComparison.Ordinal))
            {
                lines = [];
                entry.Value.Content.Admin.Add((label.Groups[1].Value.Trim(), false, lines));
                lastLineIndex = -1;
                continue;
            }

            if (Bullet().Match(trimmed) is { Success: true } b)
            {
                if (lines is null)
                {
                    // Ungrouped first entry (no `###` heading) or a bullet right after the admin heading.
                    lines = [];
                    if (inAdmin) entry.Value.Content.Admin.Add(("", false, lines));
                    else entry.Value.Content.Areas.Add(("", false, lines));
                }
                var emoji = b.Groups["emoji"].Value;
                lines.Add(new ChangelogLine(CategoryOf(emoji), emoji, b.Groups["text"].Value.Trim(), !b.Groups["label"].Success));
                lastLineIndex = lines.Count - 1;
                continue;
            }

            // Wrapped bullet: an indented continuation belongs to the previous line.
            if (trimmed.Length > 0 && line.StartsWith("  ", StringComparison.Ordinal) && lines is { Count: > 0 } && lastLineIndex >= 0 && lastLineIndex < lines.Count)
            {
                var prev = lines[lastLineIndex];
                lines[lastLineIndex] = prev with { Text = prev.Text + " " + trimmed };
            }
        }

        // Merge both languages by version; a version missing in one language falls back to the other.
        var result = new List<ChangelogEntry>();
        var byVersion = new Dictionary<VersionId, (string Version, string? Platforms, Dictionary<string, ChangelogContent> Langs)>();
        var order = new List<VersionId>();
        foreach (var (lang, entries) in perLanguage)
        {
            foreach (var (version, platforms, content) in entries)
            {
                VersionId.TryParse(version, out var id);
                if (!byVersion.TryGetValue(id, out var merged))
                {
                    merged = (version, platforms, new Dictionary<string, ChangelogContent>());
                    byVersion[id] = merged;
                    order.Add(id);
                }
                merged.Langs[lang] = content.Build();
            }
        }
        foreach (var id in order)
        {
            var (version, platforms, langs) = byVersion[id];
            if (!langs.ContainsKey("en") && langs.TryGetValue("de", out var de)) langs["en"] = de;
            if (!langs.ContainsKey("de") && langs.TryGetValue("en", out var en)) langs["de"] = en;
            result.Add(new ChangelogEntry(version, id, platforms, langs));
        }
        return result;
    }
}
