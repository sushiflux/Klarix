using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;

namespace Klarix.Api.Tests.Versioning;

// Parser of the bilingual customer changelog (also read by the release-notes script in CI).
public class ChangelogParserTests
{
    private const string Sample = """
        # Changelog

        <a id="english"></a>
        ## English

        Intro text that belongs to no entry.

        ## v2026.11.12.13.557 (β) · Docker, Windows

        ### Dashboard
        - ✨ **New:** Fresh chart.
        - 🔄 **Change:** A long line that
          wraps onto the next line.
        - 🔧 Several small bugs fixed.

        ### Accounts
        - 🔒 **Security:** Passkeys.
        - 🗑️ **Removed:** Old import.
        - ⚠️ **Deprecated:** Legacy export.

        ### 🛠️ For admins

        **Users**
        - 🔒 **Security:** Step-up for resets.

        ### General
        - 🔧 Minor polish.

        ## v2026.11.11.10.400

        ✨ **New:** Ungrouped first entry.

        ## vNEXT

        ### Ignored
        - ✨ **New:** Not released yet.

        <a id="deutsch"></a>
        ## Deutsch

        ## v2026.11.12.13.557 (β) · Docker, Windows

        ### Dashboard
        - ✨ **Neu:** Frisches Diagramm.

        ### 🛠️ Für Admins

        **Benutzer**
        - 🔒 **Sicherheit:** Step-up für Zurücksetzen.
        """;

    private static List<ChangelogEntry> Parsed(string text = Sample) => ChangelogParser.Parse(text);

    [Fact]
    public void Entries_are_found_by_their_version_headings_and_non_version_headings_are_ignored()
    {
        var entries = Parsed();
        Assert.Equal(["v2026.11.12.13.557", "v2026.11.11.10.400"], entries.Select(e => e.Version).ToArray());
        Assert.DoesNotContain(entries, e => e.Version.Contains("NEXT"));
    }

    [Fact]
    public void The_version_is_parsed_and_the_platform_list_after_the_dot_is_kept()
    {
        var entry = Parsed()[0];
        Assert.Equal(new VersionId(2026, 11, 12, 13, 557), entry.Id);
        Assert.Equal("Docker, Windows", entry.Platforms);
        Assert.Null(Parsed()[1].Platforms);
    }

    [Fact]
    public void Both_languages_are_attached_to_the_same_entry()
    {
        var entry = Parsed()[0];
        Assert.Equal(["de", "en"], entry.ByLanguage.Keys.Order().ToArray());
        Assert.Equal("Fresh chart.", entry.ByLanguage["en"].Areas[0].Lines[0].Text);
        Assert.Equal("Frisches Diagramm.", entry.ByLanguage["de"].Areas[0].Lines[0].Text);
    }

    [Fact]
    public void An_entry_missing_in_one_language_falls_back_to_the_other()
    {
        var older = Parsed()[1];   // only written in English
        Assert.Same(older.ByLanguage["en"], older.ByLanguage["de"]);
    }

    [Fact]
    public void Areas_keep_their_heading_and_the_general_area_is_flagged_in_both_languages()
    {
        var areas = Parsed()[0].ByLanguage["en"].Areas;
        Assert.Equal(["Dashboard", "Accounts", "General"], areas.Select(a => a.Name).ToArray());
        Assert.Equal([false, false, true], areas.Select(a => a.IsGeneral).ToArray());

        var german = Parsed("""
            ## v2026.11.1
            ### Allgemein
            - 🔧 Kleinigkeiten.
            """);
        Assert.True(german[0].ByLanguage["en"].Areas[0].IsGeneral);
    }

    [Theory]
    [InlineData(0, 0, "new", "✨")]
    [InlineData(0, 1, "change", "🔄")]
    [InlineData(0, 2, "fix", "🔧")]
    [InlineData(1, 0, "security", "🔒")]
    [InlineData(1, 1, "removed", "🗑️")]
    [InlineData(1, 2, "deprecated", "⚠️")]
    public void Every_emoji_maps_to_its_stable_category_key(int area, int line, string category, string emoji)
    {
        var l = Parsed()[0].ByLanguage["en"].Areas[area].Lines[line];
        Assert.Equal(category, l.Category);
        Assert.StartsWith(emoji.TrimEnd('️'), l.Emoji);
    }

    [Fact]
    public void Lines_without_a_bold_label_are_maintenance_lines_labelled_lines_are_not()
    {
        var dashboard = Parsed()[0].ByLanguage["en"].Areas[0].Lines;
        Assert.False(dashboard[0].Maintenance);   // - ✨ **New:** ...
        Assert.False(dashboard[1].Maintenance);
        Assert.True(dashboard[2].Maintenance);    // - 🔧 Several small bugs fixed.
        Assert.Equal("Several small bugs fixed.", dashboard[2].Text);
    }

    [Fact]
    public void A_wrapped_bullet_is_joined_to_its_line_with_a_single_space()
    {
        var line = Parsed()[0].ByLanguage["en"].Areas[0].Lines[1];
        Assert.Equal("A long line that wraps onto the next line.", line.Text);
    }

    [Fact]
    public void The_admin_block_is_recognised_by_its_tools_emoji_in_either_language_and_keeps_its_bold_labels()
    {
        var en = Parsed()[0].ByLanguage["en"];
        var admin = Assert.Single(en.AdminAreas);
        Assert.Equal("Users", admin.Name);
        Assert.Equal("Step-up for resets.", admin.Lines[0].Text);

        var de = Parsed()[0].ByLanguage["de"];
        Assert.Equal("Benutzer", Assert.Single(de.AdminAreas).Name);

        Assert.DoesNotContain(en.Areas, a => a.Name.Contains("admin", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_areas_after_the_admin_block_are_regular_areas_again()
    {
        var general = Parsed()[0].ByLanguage["en"].Areas.Last();
        Assert.Equal("General", general.Name);
        Assert.Equal("Minor polish.", general.Lines.Single().Text);
    }

    [Fact]
    public void The_ungrouped_first_entry_gets_one_area_with_an_empty_name()
    {
        var area = Assert.Single(Parsed()[1].ByLanguage["en"].Areas);
        Assert.Equal("", area.Name);
        Assert.Equal("Ungrouped first entry.", area.Lines.Single().Text);
        Assert.Equal("new", area.Lines.Single().Category);
    }

    [Fact]
    public void Windows_line_endings_give_the_same_result()
    {
        var crlf = Parsed(Sample.Replace("\n", "\r\n"));
        var lf = Parsed();
        Assert.Equal(lf.Select(e => e.Version), crlf.Select(e => e.Version));
        Assert.Equal(lf[0].ByLanguage["en"].Areas.Select(a => a.Name), crlf[0].ByLanguage["en"].Areas.Select(a => a.Name));
        Assert.Equal(lf[0].ByLanguage["en"].Areas[0].Lines[2].Text, crlf[0].ByLanguage["en"].Areas[0].Lines[2].Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\n")]
    [InlineData("# Changelog\n\nNothing here yet.\n")]
    [InlineData("## v\n### \n- \n**")]
    [InlineData("<a id=\"english\"></a>\n## English\n")]
    public void Empty_or_unrelated_text_yields_no_entries_and_does_not_throw(string text)
    {
        Assert.Empty(Parsed(text));
    }

    // ---------- the changelogs that actually ship ----------

    [Theory]
    [InlineData("CHANGELOG.md")]
    [InlineData("CHANGELOG.beta.md")]
    [InlineData("CHANGELOG.nightly.md")]
    public void The_shipped_changelog_files_parse_and_every_entry_is_complete(string file)
    {
        var entries = ChangelogParser.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, file)));

        // beta and nightly start empty, which is a valid state
        Assert.Equal(entries.Count, entries.Select(e => e.Version).Distinct().Count());
        foreach (var e in entries)
        {
            Assert.True(VersionId.TryParse(e.Version, out _), $"{file}: heading {e.Version} is not a version");
            Assert.True(e.ByLanguage.ContainsKey("en") && e.ByLanguage.ContainsKey("de"), $"{file}: {e.Version} lacks a language");
            Assert.NotEmpty(e.ByLanguage["en"].Areas.Concat(e.ByLanguage["en"].AdminAreas));
            Assert.All(e.ByLanguage["en"].Areas.Concat(e.ByLanguage["en"].AdminAreas).SelectMany(a => a.Lines),
                l => Assert.False(string.IsNullOrWhiteSpace(l.Text), $"{file}: {e.Version} has an empty line"));
        }
    }

    [Fact]
    public void The_release_changelog_has_at_least_one_entry_and_both_language_sections()
    {
        var text = File.ReadAllText(Path.Combine(RepoPaths.Root, "CHANGELOG.md"));
        Assert.Contains("<a id=\"english\"></a>", text);
        Assert.Contains("<a id=\"deutsch\"></a>", text);
        Assert.NotEmpty(ChangelogParser.Parse(text));
    }
}
