using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Run;
using Klarix.Updater.Tests.Fakes;
using static Klarix.Api.Versioning.UpdateProtocol;

namespace Klarix.Updater.Tests;

// Preflight: free space in the PostgreSQL data directory, where the verification restores "<db>_rollback".
// The invented database is 50 MiB, so 100 MiB must be free there.
public sealed class DatabaseVolumeTests
{
    private static string Df(long availableKib, string mount = "/var/lib/postgresql") =>
        "Filesystem     1024-blocks     Used Available Capacity Mounted on\n" +
        $"/dev/sdb1         41943040 20971520 {availableKib,9}      50% {mount}\n";

    private static async Task<(Scenario S, UpdateRunStatus Status)> Run(Action<Scenario> arrange)
    {
        var s = new Scenario();
        arrange(s);
        await new UpdateRun(s.Services()).ExecuteAsync(s.Request());
        Assert.Empty(s.InvalidStatusWrites);
        return (s, s.PublicStatus()!);
    }

    private static void RefusedBeforeAnyChange(Scenario s, UpdateRunStatus status, string code = Codes.DiskSpace)
    {
        Assert.Equal(RunStates.Refused, status.State);
        Assert.Equal(code, status.Error!.Code);
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("stop", StringComparison.Ordinal) || c.StartsWith("pull", StringComparison.Ordinal));
        Assert.DoesNotContain(s.Db.Calls, c => c.StartsWith("dump", StringComparison.Ordinal));
        Assert.True(s.Docker.App().Running);
    }

    [Fact]
    public async Task Enough_space_in_the_data_directory_passes()
    {
        var (s, status) = await Run(x => x.Docker.DfOutput = Df(200 * 1024));   // 200 MiB free
        Assert.Equal(RunStates.Succeeded, status.State);
        // Measured in the database container, at its PGDATA, without a shell.
        Assert.Contains($"exec {Scenario.DbId} df -Pk -- /var/lib/postgresql/19/docker", s.Docker.Calls);
        Assert.Contains("Datenbank-Volume (/var/lib/postgresql/19/docker): 200 MB frei, 100 MB nötig", s.RunLog(status.RunId!));
    }

    [Fact]
    public async Task Too_little_space_is_refused_with_both_numbers()
    {
        var (s, status) = await Run(x => x.Docker.DfOutput = Df(80 * 1024));    // 80 MiB free
        RefusedBeforeAnyChange(s, status);
        Assert.Equal(["100", "80", "database_volume"], status.Error!.Params);
        Assert.Contains("database volume", status.Error.Detail);
    }

    [Fact]
    public async Task Exactly_twice_the_size_is_enough() =>
        Assert.Equal(RunStates.Succeeded, (await Run(x => x.Docker.DfOutput = Df(100 * 1024))).Status.State);

    [Theory]
    [InlineData("df: unrecognized option: P\n")]
    [InlineData("")]
    [InlineData("Filesystem 1024-blocks Used Available Capacity Mounted on\n")]
    [InlineData("Filesystem 1024-blocks Used Available Capacity Mounted on\n/dev/sdb1 41943040 20971520 lots 50% /var/lib/postgresql\n")]
    public async Task Unreadable_df_output_is_refused(string output)
    {
        var (s, status) = await Run(x => x.Docker.DfOutput = output);
        RefusedBeforeAnyChange(s, status, Codes.DiskUnmeasurable);
        Assert.Equal(["database_volume"], status.Error!.Params);
        Assert.Contains("could not be measured", status.Error.Detail);
    }

    [Fact]
    public async Task Failing_df_is_refused()
    {
        var (s, status) = await Run(x => x.Docker.FailOn["exec"] = () => new DockerException("exit_126", "OCI runtime exec failed"));
        RefusedBeforeAnyChange(s, status, Codes.DiskUnmeasurable);
        Assert.Equal(["database_volume"], status.Error!.Params);
        Assert.Contains("exit_126", status.Error.Detail);
    }

    [Fact]
    public async Task A_backup_directory_that_cannot_be_measured_is_refused_with_its_own_code()
    {
        var (s, status) = await Run(x => x.Fs.AvailableBytesFailure = new IOException("The device is not ready."));
        RefusedBeforeAnyChange(s, status, Codes.DiskUnmeasurable);
        Assert.Equal(["backups"], status.Error!.Params);
        Assert.Contains("backup directory", status.Error.Detail);
        Assert.Contains("The device is not ready.", status.Error.Detail);
    }

    [Fact]
    public async Task Too_little_space_for_the_backup_names_the_backup_directory()
    {
        var (s, status) = await Run(x => x.Fs.FreeBytes = 100L * 1024 * 1024);   // the invented database is 50 MiB, so 150 MiB are needed
        RefusedBeforeAnyChange(s, status);
        Assert.Equal(["150", "100", "backups"], status.Error!.Params);
    }

    [Theory]
    [InlineData("no_service")]
    [InlineData("other_host")]
    public async Task External_database_is_skipped_and_logged(string how)
    {
        var (s, status) = await Run(x =>
        {
            if (how == "no_service") x.Docker.Containers.Remove(Scenario.DbId);
            else
            {
                x.Options = x.Options with
                {
                    DatabaseEnvironment = new Dictionary<string, string>(x.Options.DatabaseEnvironment) { ["PGHOST"] = "db.example.org" },
                };
                x.Docker.App().Env["DB_HOST"] = "db.example.org";
            }
            x.Docker.DfOutput = Df(1);   // would be refused if it were measured
        });
        Assert.Equal(RunStates.Succeeded, status.State);
        Assert.DoesNotContain(s.Docker.Calls, c => c.StartsWith("exec", StringComparison.Ordinal));
        Assert.Contains("wird nicht geprüft", s.RunLog(status.RunId!));
    }

    [Fact]
    public async Task Stopped_database_container_counts_as_external() =>
        // A stopped container of the service is not the database the updater talks to.
        Assert.Equal(RunStates.Succeeded, (await Run(x => x.Docker.Containers[Scenario.DbId].Running = false)).Status.State);

    [Theory]
    [InlineData("Filesystem     1024-blocks     Used Available Capacity Mounted on\n/dev/sdb1 100 50 42 50% /var/lib/postgresql\n", 42L * 1024)]
    // BusyBox (Alpine images) prints the same columns.
    [InlineData("Filesystem           1024-blocks    Used Available Capacity Mounted on\noverlay                 1000     10       990   1% /\n", 990L * 1024)]
    // Spaces in the file system name and in the mount point.
    [InlineData("Filesystem 1024-blocks Used Available Capacity Mounted on\n//nas/share data 300 100 200 34% /mnt/pg data\n", 200L * 1024)]
    [InlineData("Filesystem 1024-blocks Used Available Capacity Mounted on\r\nnone 300 100 200 - /data\r\n", 200L * 1024)]
    public void Df_output_is_parsed(string output, long expected) =>
        Assert.Equal(expected, DatabaseVolume.ParseAvailableBytes(output));

    [Theory]
    [InlineData(null)]
    [InlineData("Filesystem 1024-blocks Used Available Capacity Mounted on\na 1 1 1 1% /x\nb 1 1 1 1% /y\n")]   // two file systems
    [InlineData("Size Used Avail\n/dev/sdb1 1 1 1 1% /x\n")]
    [InlineData("Filesystem 1024-blocks Used Available Capacity Mounted on\n/dev/sdb1 1 1 99999999999999999999 1% /x\n")]
    [InlineData("Filesystem 1024-blocks Used Available Capacity Mounted on\n/dev/sdb1 1 1 -5 1% /x\n")]
    public void Unexpected_df_output_gives_no_number(string? output) =>
        Assert.Null(DatabaseVolume.ParseAvailableBytes(output));

    private static ContainerInfo Container(Dictionary<string, string> env, params MountInfo[] mounts) =>
        new(Scenario.DbId, "klarix-postgres-1", "postgres:19", Scenario.DbImage, true, 0, new Dictionary<string, string>(), mounts, env);

    [Fact]
    public void Data_directory_comes_from_pgdata_then_the_mount_then_the_old_default()
    {
        var volume = new MountInfo("volume", "/var/lib/docker/volumes/x/_data", "/var/lib/postgresql", "x");
        Assert.Equal("/var/lib/postgresql/19/docker", DatabaseVolume.DataDirectory(Container(new() { ["PGDATA"] = "/var/lib/postgresql/19/docker" }, volume)));
        Assert.Equal("/var/lib/postgresql", DatabaseVolume.DataDirectory(Container(new() { ["PGDATA"] = "relative/path" }, volume)));
        Assert.Equal("/var/lib/postgresql/data", DatabaseVolume.DataDirectory(Container(new(),
            volume, new MountInfo("volume", "/v/y", "/var/lib/postgresql/data", "y"))));
        Assert.Equal(DatabaseVolume.LegacyDataDirectory, DatabaseVolume.DataDirectory(Container(new())));
    }

    [Fact]
    public void Exec_command_line_has_no_shell()
    {
        Assert.Equal(["exec", Scenario.DbId, "df", "-Pk", "--", "-weird path"], DockerCli.ExecArgs(Scenario.DbId, DatabaseVolume.DfCommand("-weird path")));
        Assert.Equal("bad_container_id", Assert.Throws<DockerException>(() => DockerCli.ExecArgs("--privileged", ["df"])).Reason);
    }
}
