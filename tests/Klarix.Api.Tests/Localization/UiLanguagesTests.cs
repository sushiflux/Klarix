using Klarix.Api.Localization;
using Microsoft.AspNetCore.Http;

namespace Klarix.Api.Tests.Localization;

// Which language an API answer is written in: the Accept-Language header decides, German is the fallback.
public class UiLanguagesTests
{
    [Theory]
    [InlineData("de", UiLanguage.De)]
    [InlineData("en", UiLanguage.En)]
    [InlineData("EN", UiLanguage.En)]
    [InlineData("de-DE", UiLanguage.De)]
    [InlineData("en-GB", UiLanguage.En)]
    [InlineData(" en ", UiLanguage.En)]
    // The browser's own header: the language with the highest weight among the supported ones wins.
    [InlineData("en-US,en;q=0.9,de;q=0.8", UiLanguage.En)]
    [InlineData("de-DE,de;q=0.9,en;q=0.8", UiLanguage.De)]
    [InlineData("en;q=0.5, de;q=0.9", UiLanguage.De)]
    // Equal weight: the one listed first.
    [InlineData("en, de", UiLanguage.En)]
    [InlineData("de, en", UiLanguage.De)]
    // Unsupported languages are skipped, not turned into the fallback when a supported one follows.
    [InlineData("fr-FR,fr;q=0.9,en;q=0.5", UiLanguage.En)]
    public void The_best_supported_language_is_chosen(string header, UiLanguage expected) =>
        Assert.Equal(expected, UiLanguages.Resolve(header));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("fr")]
    [InlineData("fr-FR,fr;q=0.9,es;q=0.8")]
    [InlineData("*")]
    [InlineData("en;q=0")]                 // explicitly not acceptable
    [InlineData("english")]                // not a language tag of ours
    [InlineData(";;;,,,q=")]
    [InlineData("en;q=abc, ;;")]           // an unreadable weight counts as the default weight of 1
    public void Anything_else_falls_back_to_German_except_a_readable_English(string? header)
    {
        var language = UiLanguages.Resolve(header);
        Assert.Equal(header is "en;q=abc, ;;" ? UiLanguage.En : UiLanguage.De, language);
    }

    [Fact]
    public void A_very_long_header_is_read_only_up_to_the_first_entries()
    {
        var header = string.Join(",", Enumerable.Repeat("fr", 200)) + ",en";
        Assert.Equal(UiLanguage.De, UiLanguages.Resolve(header));
    }

    [Fact]
    public void The_header_of_the_request_is_read_and_a_missing_request_means_German()
    {
        var http = new DefaultHttpContext();
        Assert.Equal(UiLanguage.De, UiLanguages.Resolve(http));

        http.Request.Headers.AcceptLanguage = "en";
        Assert.Equal(UiLanguage.En, UiLanguages.Resolve(http));

        Assert.Equal(UiLanguage.De, UiLanguages.Resolve((HttpContext?)null));
    }

    [Fact]
    public void A_message_is_written_in_the_asked_language_and_binds_its_values()
    {
        var m = Messages.Validation.MaxLength.With(64);
        Assert.Equal("Höchstens 64 Zeichen erlaubt.", m.In(UiLanguage.De));
        Assert.Equal("At most 64 characters allowed.", m.In(UiLanguage.En));
        Assert.Equal("Höchstens 64 Zeichen erlaubt.", m.ToString());   // German is the default text
    }

    [Fact]
    public void A_value_that_is_itself_a_message_follows_the_language_of_its_parent()
    {
        var m = Messages.Auth.AccountLocked.With(Messages.Units.Minutes(15));
        Assert.Equal("Zu viele fehlgeschlagene Versuche für dieses Konto. Bitte in 15 Minuten erneut versuchen.", m.In(UiLanguage.De));
        Assert.Equal("Too many failed attempts for this account. Please try again in 15 minutes.", m.In(UiLanguage.En));

        Assert.Equal("in 1 Minute", "in " + Messages.Units.Minutes(1).In(UiLanguage.De));
        Assert.Equal("in 1 minute", "in " + Messages.Units.Minutes(1).In(UiLanguage.En));
    }

    [Fact]
    public void Numbers_and_dates_are_formatted_the_same_way_in_both_languages()
    {
        // Culture-invariant, like the texts always were: no "1.000,5" in German, no surprise in English.
        Assert.Equal("At most 1000000000000 allowed.", Messages.Validation.AtMost.With(1_000_000_000_000m).In(UiLanguage.En));
        Assert.Equal("Höchstens 1000000000000 erlaubt.", Messages.Validation.AtMost.With(1_000_000_000_000m).In(UiLanguage.De));
        Assert.Contains("2026-12-01 09:05 UTC", Messages.Update.RateLimitedUntil.With(new DateTime(2026, 12, 1, 9, 5, 0)).In(UiLanguage.De));
    }

    [Fact]
    public void Text_that_someone_else_wrote_is_passed_on_unchanged_even_with_braces()
    {
        var m = Msg.Verbatim("Wartung {0} bis 18 Uhr");
        Assert.Equal("Wartung {0} bis 18 Uhr", m.In(UiLanguage.De));
        Assert.Equal("Wartung {0} bis 18 Uhr", m.In(UiLanguage.En));
    }

    [Fact]
    public void The_two_texts_the_frontend_reserves_room_for_read_exactly_like_this()
    {
        Assert.Equal("The selected account (Id 42) was not found or does not belong to you.",
            Messages.Validation.AccountNotOwned.With(42).In(UiLanguage.En));
        Assert.Equal("The user name must not mix letters from different scripts (e.g. Latin and Cyrillic or Greek letters), because they can look confusingly alike.",
            Messages.Users.UsernameMixedScripts.In(UiLanguage.En));
    }
}
