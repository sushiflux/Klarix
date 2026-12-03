using System.Net;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Configuration;

namespace Klarix.Api.Tests.Backups;

// BACKUP_PATH moves the backup folder out of the data folder (the image sets it when a folder is mapped to /backups).
public class BackupPathTests
{
    [Fact]
    public void Without_BACKUP_PATH_the_backups_lie_in_the_data_folder_and_a_blank_value_counts_as_unset()
    {
        using var dir = new TempDir();

        Assert.Equal(Path.Combine(dir.Path, "backups"), new DatabaseLocation(dir.Path).BackupRoot);
        Assert.Equal(Path.Combine(dir.Path, "backups"), DatabaseLocation.FromConfiguration(dir.Path, Config(null)).BackupRoot);
        Assert.Equal(Path.Combine(dir.Path, "backups"), DatabaseLocation.FromConfiguration(dir.Path, Config("  ")).BackupRoot);
    }

    [Fact]
    public void BACKUP_PATH_from_the_configuration_is_the_backup_folder_and_the_data_files_stay_where_they_are()
    {
        using var dir = new TempDir();
        using var elsewhere = new TempDir();

        var location = DatabaseLocation.FromConfiguration(dir.Path, Config($" {elsewhere.Path} "));

        Assert.Equal(Path.GetFullPath(elsewhere.Path), location.BackupRoot);
        Assert.Equal(Path.Combine(dir.Path, "klarix.db"), location.FilePath);
    }

    private static IConfiguration Config(string? backupPath) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [DatabaseLocation.BackupPathVariable] = backupPath }).Build();
}

// The whole app with BACKUP_PATH set in its environment: the page names the folder and a backup lands there, not in the data folder.
public sealed class BackupPathApp() : KlarixApp([])
{
    public const string FolderName = "mapped-backups";

    public string Folder => Path.Combine(DataPath, FolderName);

    protected override Task<IReadOnlyDictionary<string, string>> BeforeStartAsync(string dataPath) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["BACKUP_PATH"] = Path.Combine(dataPath, FolderName) });
}

public class BackupPathApiTests(BackupPathApp app) : IClassFixture<BackupPathApp>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_manual_backup_is_written_to_BACKUP_PATH_and_the_system_page_names_that_folder()
    {
        using var client = app.Client(bearer: await app.AdminTokenAsync());

        var created = await client.PostAsync("/api/system/backups", null, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var file = (await created.JsonAsync()).GetProperty("file").GetString()!;

        Assert.True(File.Exists(Path.Combine(app.Folder, "manual", file)));
        Assert.False(Directory.Exists(Path.Combine(app.DataPath, "backups")));
        var stats = await (await client.GetAsync("/api/system/db-stats", Ct)).JsonAsync();
        Assert.Equal(app.Folder, stats.GetProperty("backups").GetProperty("folder").GetString());
    }
}
