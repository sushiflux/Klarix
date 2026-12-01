using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Versioning;

namespace Klarix.Api.Tests.Services;

// Every code the updater may write has a text in both languages, and the app never builds a sentence the updater
// did not mean: a code it does not know gets the generic text. (The catalogue tests check completeness and placeholders
// of every Msg; these check the mapping from code to text.)
public sealed class UpdateErrorMessagesTests
{
    [Fact]
    public void Every_code_of_the_protocol_has_a_text_and_every_text_has_a_code_of_the_protocol()
    {
        var known = Messages.Update.KnownUpdaterCodes.Order(StringComparer.Ordinal).ToArray();
        var protocol = UpdateProtocol.UpdaterErrorCodes.All.Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(protocol, known);
    }

    [Fact]
    public void Every_code_gives_a_complete_text_in_both_languages_with_and_without_params()
    {
        foreach (var code in UpdateProtocol.UpdaterErrorCodes.All)
        {
            foreach (var language in Enum.GetValues<UiLanguage>())
            {
                var plain = Messages.Update.ForUpdaterError(code, null).In(language);
                var withParams = Messages.Update.ForUpdaterError(code, ["alpha", "beta", "gamma"]).In(language);
                Assert.False(string.IsNullOrWhiteSpace(plain), $"{code} ({language})");
                Assert.DoesNotMatch(@"\{\d", plain);
                Assert.DoesNotMatch(@"\{\d", withParams);
                Assert.DoesNotContain(code, plain);   // a known code reads as a sentence, not as the code
            }
        }
    }

    [Fact]
    public void The_params_land_where_the_contract_puts_them()
    {
        Assert.Equal("Die Version v1 steht nicht in der Liste der veröffentlichten Releases. Es wurde nichts verändert.",
            Messages.Update.ForUpdaterError("updater.target_not_offered", ["v1"]).In(UiLanguage.De));
        Assert.Equal("A newer version (v3) than v2 exists meanwhile. Check for updates again. Nothing was changed.",
            Messages.Update.ForUpdaterError("updater.target_outdated", ["v2", "v3"]).In(UiLanguage.En));
        Assert.Equal("The new container reports version v5 instead of v4. The old version and its data were restored.",
            Messages.Update.ForUpdaterError("updater.version_mismatch", ["v4", "v5"]).In(UiLanguage.En));
    }

    [Fact]
    public void The_disk_space_text_names_where_the_space_is_short()
    {
        Assert.Equal("Zu wenig Platz im Sicherungsordner: 150 MB nötig, 100 MB frei. Schaffe dort Platz und versuche es erneut. Es wurde nichts verändert.",
            Messages.Update.ForUpdaterError("updater.disk_space", ["150", "100", "backups"]).In(UiLanguage.De));
        Assert.Equal("Not enough space in the backup folder: 150 MB needed, 100 MB free. Free up space there and try again. Nothing was changed.",
            Messages.Update.ForUpdaterError("updater.disk_space", ["150", "100", "backups"]).In(UiLanguage.En));

        var german = Messages.Update.ForUpdaterError("updater.disk_space", ["100", "80", "database_volume"]).In(UiLanguage.De);
        Assert.Contains("Datenspeicher der Datenbank", german);
        Assert.Contains("100 MB nötig, 80 MB frei", german);
        var english = Messages.Update.ForUpdaterError("updater.disk_space", ["100", "80", "database_volume"]).In(UiLanguage.En);
        Assert.Contains("database's data volume", english);
        Assert.Contains("100 MB needed, 80 MB free", english);
    }

    [Theory]
    [InlineData(null)]                    // an updater from before the location existed
    [InlineData("somewhere_new")]         // a location a newer updater added
    [InlineData("{0}")]
    public void Without_a_known_location_the_disk_space_text_stays_the_one_for_the_backup(string? location)
    {
        string[] args = location is null ? ["150", "100"] : ["150", "100", location];
        Assert.Equal("Zu wenig Platz für die Sicherung: 150 MB nötig, 100 MB frei. Es wurde nichts verändert.",
            Messages.Update.ForUpdaterError("updater.disk_space", args).In(UiLanguage.De));
        Assert.Equal("Not enough space for the backup: 150 MB needed, 100 MB free. Nothing was changed.",
            Messages.Update.ForUpdaterError("updater.disk_space", args).In(UiLanguage.En));
    }

    [Fact]
    public void A_space_that_cannot_be_measured_has_its_own_text_per_location()
    {
        Assert.Contains("im Sicherungsordner konnte nicht gemessen werden",
            Messages.Update.ForUpdaterError("updater.disk_unmeasurable", ["backups"]).In(UiLanguage.De));
        Assert.Contains("in the backup folder could not be measured",
            Messages.Update.ForUpdaterError("updater.disk_unmeasurable", ["backups"]).In(UiLanguage.En));
        Assert.Contains("im Datenspeicher der Datenbank",
            Messages.Update.ForUpdaterError("updater.disk_unmeasurable", ["database_volume"]).In(UiLanguage.De));
        Assert.Contains("database's data volume",
            Messages.Update.ForUpdaterError("updater.disk_unmeasurable", ["database_volume"]).In(UiLanguage.En));

        // No or an unknown location: a text that does not claim one.
        foreach (var args in new string[]?[] { null, [], ["elsewhere"] })
        {
            var text = Messages.Update.ForUpdaterError("updater.disk_unmeasurable", args).In(UiLanguage.En);
            Assert.StartsWith("The free space could not be measured.", text);
        }
    }

    [Fact]
    public void An_unknown_code_gets_the_generic_text_with_the_code_in_it()
    {
        var text = Messages.Update.ForUpdaterError("updater.brand_new", ["x"]);

        Assert.Equal("Das Update ist fehlgeschlagen (updater.brand_new). Einzelheiten stehen im Protokoll des Updaters.", text.In(UiLanguage.De));
        Assert.Equal("The update failed (updater.brand_new). The details are in the updater's log.", text.In(UiLanguage.En));
    }

    [Fact]
    public void Params_with_braces_or_format_text_are_shown_as_they_are()
    {
        // The updater's params are plain strings from another program: they are values, never part of the template.
        var text = Messages.Update.ForUpdaterError("updater.pull_failed", ["{0}", "{1:x} {2}"]).In(UiLanguage.En);

        Assert.Equal("The image {0} could not be pulled ({1:x} {2}). Nothing was changed.", text);
    }

    [Fact]
    public void The_new_error_codes_are_the_ones_of_the_contract()
    {
        Assert.Equal("update.platform_manual", ErrorCodes.UpdatePlatformManual);
        Assert.Equal("update.updater_unavailable", ErrorCodes.UpdateUpdaterUnavailable);
        Assert.Equal("update.updater_outdated", ErrorCodes.UpdateUpdaterOutdated);
        Assert.Equal("update.not_available", ErrorCodes.UpdateNotAvailable);
        Assert.Equal("update.target_mismatch", ErrorCodes.UpdateTargetMismatch);
        Assert.Equal("update.busy", ErrorCodes.UpdateBusy);
        Assert.Equal("update.running_work", ErrorCodes.UpdateRunningWork);
        Assert.Equal("update.request_failed", ErrorCodes.UpdateRequestFailed);
        Assert.Equal("update.updater_not_responding", ErrorCodes.UpdateUpdaterNotResponding);
    }
}
