using System.Text;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Versioning;
using Codes = Klarix.Api.Versioning.UpdateProtocol.ProtocolErrorCodes;

namespace Klarix.Api.Tests.Versioning;

// Protocol 2 (SQLite everywhere): what an app of protocol 2 accepts from and refuses of updaters of protocol 1 and 3,
// and the texts for the data folder as a disk location. The move from the last PostgreSQL version to the first SQLite
// version is run by the installed updater of protocol 1; its last status file (schema 1) must still read as a sentence.
public sealed class UpdateProtocol2Tests
{
    private const string RunId = "5b1e7c20-9a3d-4f6e-8c21-0d4f3a9b7e55";
    private static readonly DateTime T0 = new(2026, 12, 2, 9, 30, 0, DateTimeKind.Utc);
    private static readonly string Digest = "sha256:" + new string('b', 64);
    private static readonly string Digest2 = "sha256:" + new string('c', 64);

    // The last run of an updater of protocol 1: a PostgreSQL dump as the backup and a disk error in the database volume.
    private static UpdateRunStatus LastRunOfAnUpdater1() => new(
        1, RunId, "rolled_back", "rollback_health", 9, 12, 100,
        [new UpdateStepStatus("preflight", "done", T0, T0.AddSeconds(3))],
        "v2026.12.1.0.4100", "v2026.12.2.0.4200", Digest, Digest2, false, true, true,
        "klarix-2026.12.1.0.4100-to-2026.12.2.0.4200-20261202-093004.dump",
        T0, T0.AddSeconds(90), T0.AddSeconds(90),
        new UpdateRunError("updater.disk_space", ["320", "75", "database_volume"], "df: 75 MB free", "run.log"));

    private static UpdaterHeartbeat Heartbeat() => new(
        UpdateProtocol.Version, UpdateProtocol.Version, "v2026.12.2.0.4200", T0, true, "klarix", "klarix", "nightly", true, null);

    [Fact]
    public void The_protocol_is_2_and_status_files_of_schema_1_are_still_read()
    {
        Assert.Equal(2, UpdateProtocol.Version);
        Assert.Equal(1, UpdateProtocol.OldestStatusSchema);
    }

    [Fact]
    public void The_last_status_of_an_updater_1_reads_back_with_its_dump_and_its_database_volume()
    {
        var written = LastRunOfAnUpdater1();
        Assert.Null(UpdateProtocol.Validate(written));
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(written));
        Assert.StartsWith("{\"schema\":1,", json);

        var read = UpdateProtocol.ParseStatus(json);
        Assert.True(read.IsValid, read.Error?.ToString());
        Assert.Equal(1, read.Value!.Schema);
        Assert.EndsWith(".dump", read.Value.BackupFile);
        Assert.Equal(["320", "75", "database_volume"], read.Value.Error!.Params);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Status_files_of_an_unknown_schema_are_refused(int schema)
    {
        var json = Encoding.UTF8.GetString(UpdateProtocol.Serialize(LastRunOfAnUpdater1()))
            .Replace("{\"schema\":1,", "{\"schema\":" + schema + ",", StringComparison.Ordinal);
        Assert.Equal(Codes.SchemaUnsupported, UpdateProtocol.ParseStatus(json).Error!.Code);
    }

    [Fact]
    public void A_status_of_schema_2_with_a_sqlite_backup_and_the_data_folder_is_valid()
    {
        var status = LastRunOfAnUpdater1() with
        {
            Schema = 2,
            BackupFile = "klarix-2026.12.2.0.4200-to-2026.12.3.0.4300-20261202-093004.db",
            Error = new UpdateRunError("updater.disk_space", ["120", "40", "data_volume"], "statfs: 40 MB free", "run.log"),
        };
        var read = UpdateProtocol.ParseStatus(UpdateProtocol.Serialize(status));
        Assert.True(read.IsValid, read.Error?.ToString());
        Assert.Equal(["120", "40", "data_volume"], read.Value!.Error!.Params);
    }

    [Fact]
    public void A_request_of_schema_1_is_refused_on_both_sides()
    {
        const string fromAnApp1 =
            """{"schema":1,"id":"5b1e7c20-9a3d-4f6e-8c21-0d4f3a9b7e55","action":"update","fromVersion":"v2026.12.1.0.4100","targetVersion":"v2026.12.2.0.4200","targetChannel":"nightly","requestedAt":"2026-12-02T09:30:00Z","requestedBy":{"userId":1,"userName":"admin"}}""";
        var error = UpdateProtocol.ParseRequest(fromAnApp1).Error!;
        Assert.Equal(Codes.SchemaUnsupported, error.Code);
        Assert.Equal("schema", error.Field);
    }

    [Theory]
    [InlineData(1)]   // an updater of protocol 1 (PostgreSQL): the app shows how to update the updater
    [InlineData(3)]   // a newer updater
    public void A_heartbeat_of_another_protocol_is_refused_and_still_recognised(int protocol)
    {
        var json = $$"""{"schema":{{protocol}},"protocol":{{protocol}},"version":"v2026.12.1.0.4100","heartbeatAt":"2026-12-02T09:30:00Z","dockerOk":true,"project":"klarix","service":"klarix","channelTag":"nightly","ready":true}""";
        var result = UpdateProtocol.ParseHeartbeat(json);
        Assert.Equal(Codes.ProtocolMismatch, result.Error!.Code);
        Assert.Equal("protocol", result.Error.Field);
        Assert.Equal(protocol, UpdateProtocol.PeekHeartbeat(json)!.Protocol);
    }

    [Fact]
    public void A_heartbeat_of_protocol_2_is_written_and_read()
    {
        var bytes = UpdateProtocol.Serialize(Heartbeat());
        Assert.StartsWith("{\"schema\":2,\"protocol\":2,", Encoding.UTF8.GetString(bytes));
        Assert.Equal(Heartbeat(), UpdateProtocol.ParseHeartbeat(bytes).Value);
    }

    [Fact]
    public void The_data_folder_is_a_known_disk_location()
    {
        Assert.Equal("data_volume", UpdateProtocol.DiskLocations.DataVolume);
        Assert.True(UpdateProtocol.DiskLocations.IsKnown("data_volume"));
        Assert.True(UpdateProtocol.DiskLocations.IsKnown("database_volume"));   // status files of updaters of protocol 1
        Assert.True(UpdateProtocol.DiskLocations.IsKnown("backups"));
        Assert.False(UpdateProtocol.DiskLocations.IsKnown("data"));
    }

    [Fact]
    public void Too_little_space_in_the_data_folder_has_its_own_text()
    {
        Assert.Equal(
            "Zu wenig Platz im Datenordner von Klarix: 120 MB nötig, 40 MB frei. Dort entsteht beim Zurücksetzen eine Kopie der Datenbank. Schaffe Platz und versuche es erneut. Es wurde nichts verändert.",
            Messages.Update.ForUpdaterError("updater.disk_space", ["120", "40", "data_volume"]).In(UiLanguage.De));
        Assert.Equal(
            "Not enough space in Klarix's data folder: 120 MB needed, 40 MB free. A copy of the database is placed there when an update is rolled back. Free up space and try again. Nothing was changed.",
            Messages.Update.ForUpdaterError("updater.disk_space", ["120", "40", "data_volume"]).In(UiLanguage.En));
    }

    [Fact]
    public void Unmeasurable_space_in_the_data_folder_has_its_own_text()
    {
        Assert.Equal(
            "Der freie Platz im Datenordner von Klarix konnte nicht gemessen werden. Aus Vorsicht wurde nichts verändert; die Ursache steht in den Einzelheiten.",
            Messages.Update.ForUpdaterError("updater.disk_unmeasurable", ["data_volume"]).In(UiLanguage.De));
        Assert.Equal(
            "The free space in Klarix's data folder could not be measured. To be safe nothing was changed; the cause is in the details.",
            Messages.Update.ForUpdaterError("updater.disk_unmeasurable", ["data_volume"]).In(UiLanguage.En));
    }

    [Fact]
    public void The_codes_only_updaters_of_protocol_1_write_keep_their_texts()
    {
        var generic = Messages.Update.RunFailedGeneric.With("x").In(UiLanguage.En);
        foreach (var code in UpdateProtocol.UpdaterErrorCodes.OnlyProtocol1)
        {
            Assert.Contains(code, UpdateProtocol.UpdaterErrorCodes.All);
            var text = Messages.Update.ForUpdaterError(code, ["16", "17"]).In(UiLanguage.En);
            Assert.NotEqual(generic, text);
            Assert.DoesNotContain(code, text);
        }
    }
}
