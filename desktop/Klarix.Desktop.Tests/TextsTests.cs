using System.Globalization;
using Klarix.Api.Data.Sqlite;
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
            ["KLX-DESK-DATA-01", "KLX-DESK-DATA-02", "KLX-DESK-DATA-03", "KLX-DESK-RUN-01", "KLX-DESK-RUN-02", "KLX-DESK-START-01", "KLX-DESK-START-02", "KLX-DESK-UI-01", "KLX-DESK-UPD-01", "KLX-DESK-WV-01"],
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

    [Theory]
    [InlineData((int)DataFolderProtection.ForeignKind.Name, "nicht zu Klarix gehört", "not Klarix's")]
    [InlineData((int)DataFolderProtection.ForeignKind.Link, "Umleitung", "redirection")]
    [InlineData((int)DataFolderProtection.ForeignKind.Owner, "anderen Windows-Konto", "another Windows account")]
    [InlineData((int)DataFolderProtection.ForeignKind.Unreadable, "nicht prüfen. Ursache: Zugriff verweigert", "cannot check")]
    [InlineData((int)DataFolderProtection.ForeignKind.DriveRoot, "oberste Ebene eines Laufwerks", "top level of a drive")]
    public void A_refused_data_folder_names_the_folder_the_entry_and_the_real_reason(int value, string reasonDe, string reasonEn)
    {
        var kind = (DataFolderProtection.ForeignKind)value;
        var refusal = new DataFolderRefusal(@"D:\Shared", new DataFolderProtection.Foreign(@"D:\Shared\entry", kind, "Zugriff verweigert"), AboutFolder: false);
        foreach (var (language, reason) in new[] { ("de", reasonDe), ("en", reasonEn) })
        {
            Texts.Language = language;
            var text = Texts.DataFolderFinding(refusal);
            Assert.Contains(@": D:\Shared" + Environment.NewLine, text);
            Assert.Contains(reason, text);
            if (kind != DataFolderProtection.ForeignKind.DriveRoot) Assert.Contains(@"D:\Shared\entry", text);
            // Another owner or an unreadable folder is not called a foreign file
            if (kind != DataFolderProtection.ForeignKind.Name) Assert.DoesNotContain(language == "de" ? "nicht zu Klarix gehört" : "not Klarix's", text);
            if (kind is DataFolderProtection.ForeignKind.Owner or DataFolderProtection.ForeignKind.Unreadable) Assert.DoesNotContain("entry", Texts.DataFolderFinding(refusal with { AboutFolder = true }));
        }
        Assert.Contains(@"D:\Shared\entry", refusal.Details);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void The_way_out_of_a_refused_folder_names_the_variable_and_everything_that_has_to_come_along(string language)
    {
        Texts.Language = language;
        var text = Texts.Description(HostErrorCode.DataFolderNotOwn);
        var paths = new DesktopPaths(@"C:\data");
        foreach (var path in new[] { paths.KeysDirectory, paths.BackupDirectory, paths.LogDirectory, paths.WebViewDirectory, paths.ProgramSettingsFile, paths.PortFile, paths.WindowStateFile }) Assert.Contains(Path.GetFileName(path), text);
        foreach (var name in new[] { DatabaseLocation.FileName, DatabaseLocation.MarkerFileName, DatabaseLocation.LockFileName, DesktopPaths.DataDirectoryVariable }) Assert.Contains(name, text);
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
