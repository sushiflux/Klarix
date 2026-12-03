using System.Globalization;
using Klarix.Desktop.Hosting;
using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

[Collection("Process state")]
public sealed class TextsTests : IDisposable
{
    private readonly string _language = Texts.Language;

    public void Dispose() => Texts.Language = _language;

    public static TheoryData<int> AllCodes { get; } = [.. Enum.GetValues<HostErrorCode>().Select(c => (int)c)];

    [Fact]
    public void The_codes_are_exactly_the_table_of_the_contract_and_unique()
    {
        var codes = Enum.GetValues<HostErrorCode>().Select(HostErrors.Code).ToList();
        Assert.Equal(
            ["KLX-DESK-DATA-01", "KLX-DESK-DATA-02", "KLX-DESK-RUN-01", "KLX-DESK-RUN-02", "KLX-DESK-START-01", "KLX-DESK-START-02", "KLX-DESK-UI-01", "KLX-DESK-UPD-01", "KLX-DESK-WV-01"],
            codes.Order().ToArray());
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(AllCodes))]
    public void Every_code_has_a_german_and_an_english_title_and_description(int value)
    {
        var code = (HostErrorCode)value;
        Texts.Language = "de";
        var (titleDe, descriptionDe) = (Texts.Title(code), Texts.Description(code));
        Texts.Language = "en";
        var (titleEn, descriptionEn) = (Texts.Title(code), Texts.Description(code));
        foreach (var text in new[] { titleDe, descriptionDe, titleEn, descriptionEn }) Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.NotEqual(titleDe, titleEn);
        Assert.NotEqual(descriptionDe, descriptionEn);
        Assert.DoesNotContain("KLX-DESK", titleDe + descriptionDe + titleEn + descriptionEn);
        // The user never reads "Server": the program is one program, its inner part is called the background service
        Assert.DoesNotContain("server", (titleDe + descriptionDe + titleEn + descriptionEn).ToLowerInvariant());
    }

    [Fact]
    public void Every_visible_text_exists_in_both_languages()
    {
        var getters = typeof(Texts).GetProperties().Where(p => p.PropertyType == typeof(string) && p.GetMethod!.IsStatic && p.Name != "Language").ToList();
        Assert.NotEmpty(getters);
        foreach (var getter in getters)
        {
            Texts.Language = "de";
            var de = (string)getter.GetValue(null)!;
            Texts.Language = "en";
            var en = (string)getter.GetValue(null)!;
            Assert.False(string.IsNullOrWhiteSpace(de) || string.IsNullOrWhiteSpace(en), getter.Name);
            Assert.DoesNotContain("server", (de + en).ToLowerInvariant());
            if (getter.Name != "Product") Assert.NotEqual(de, en);
        }
    }

    [Theory]
    [InlineData("de", "en", "de")]
    [InlineData("en", "de", "en")]
    [InlineData(null, "de", "de")]
    [InlineData(null, "de-AT", "de")]
    [InlineData(null, "en-US", "en")]
    [InlineData(null, "fr-FR", "en")]
    [InlineData("fr", "de", "de")]
    [InlineData("", "ja-JP", "en")]
    public void The_language_is_the_saved_one_else_windows_german_else_english(string? saved, string windows, string expected) =>
        Assert.Equal(expected, Texts.Resolve(saved, CultureInfo.GetCultureInfo(windows)));

    [Fact]
    public void The_report_for_the_clipboard_has_the_code_title_description_details_and_a_footer()
    {
        var at = new DateTimeOffset(2026, 12, 3, 14, 5, 9, TimeSpan.FromHours(1));
        var report = Dialogs.BuildReport("KLX-DESK-START-01", "Title", "  Description.  ", " details here ", "2026.12.20", at);
        var lines = report.Split(["\r\n", "\n"], StringSplitOptions.None);
        Assert.Equal("KLX-DESK-START-01 – Title", lines[0]);
        Assert.Contains("Description.", lines);
        Assert.Contains("details here", lines);
        Assert.Contains("Code: KLX-DESK-START-01", lines);
        Assert.Equal("Klarix 2026.12.20 · 2026-12-03 14:05:09 +01:00", lines[^1]);
    }

    [Fact]
    public void Without_details_and_version_the_report_has_neither()
    {
        var report = Dialogs.BuildReport("C", "T", "D", null, null, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        Assert.StartsWith("C – T", report);
        Assert.EndsWith("Klarix · 2026-01-02 03:04:05 +00:00", report);
        Assert.Equal(1, report.Split("D").Length - 1);
    }
}
