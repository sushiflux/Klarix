using Klarix.Api.Versioning;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using Klarix.Updater.Run;

namespace Klarix.Updater.Tests.Fakes;

// A complete, invented Compose installation on the nightly channel: app v2026.12.1.0.1 running, release
// list offering v2026.12.12.0.88, database "klarix" with a few made-up tables. Every test changes only the
// part it is about. All numbers and names here are invented.
public sealed class Scenario
{
    public const string Password = "Example-Db-Passw0rd-not-real";
    public const string OldVersion = "v2026.12.1.0.1";
    public const string NewVersion = "v2026.12.12.0.88";
    public const string OldImage = "sha256:1111111111111111111111111111111111111111111111111111111111111111";
    public const string NewImage = "sha256:2222222222222222222222222222222222222222222222222222222222222222";
    public const string NewDigest = "sha256:3333333333333333333333333333333333333333333333333333333333333333";
    public const string SelfImage = "sha256:4444444444444444444444444444444444444444444444444444444444444444";
    public const string NewUpdaterImage = "sha256:5555555555555555555555555555555555555555555555555555555555555555";
    public const string AppId = "a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0a0";
    public const string SelfId = "5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f5e1f";
    public const string DbId = "d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0d0";
    public const string DbImage = "sha256:6666666666666666666666666666666666666666666666666666666666666666";
    public const string Hostname = "5e1f5e1f5e1f";
    public const string Repo = "ghcr.io/sushiflux/klarix";
    public const string Source = "https://github.com/sushiflux/Klarix";

    public FakeClock Clock { get; } = new(new DateTime(2026, 12, 1, 14, 5, 0, DateTimeKind.Utc));
    public FakeFileSystem Fs { get; } = new();
    public FakeDocker Docker { get; } = new();
    public FakeDatabase Db { get; }
    public FakeProbe Probe { get; }
    public FakeReleaseSource Source_ { get; } = new();
    public StringWriter Stdout { get; } = new();
    public List<string> StatusStates { get; } = [];
    public List<string> InvalidStatusWrites { get; } = [];
    public UpdaterOptions Options { get; set; }

    public Scenario()
    {
        Db = new FakeDatabase(Fs);
        Probe = new FakeProbe(Docker);
        Fs.Now = () => Clock.UtcNow;
        Docker.Now = () => Clock.UtcNow;
        Options = new UpdaterOptions
        {
            Database = "klarix",
            DatabaseEnvironment = new Dictionary<string, string> { ["PGHOST"] = "postgres", ["PGUSER"] = "klarix", ["PGPASSWORD"] = Password },
            OwnVersion = OldVersion,
            OwnChannel = BuildChannel.Nightly,
            Secrets = [Password],
        };

        // Every status file the updater writes must pass the app's own reader.
        Fs.OnWrite = (path, bytes) =>
        {
            if (path != "/update/status.json") return;
            var parsed = UpdateProtocol.ParseStatus(bytes);
            if (parsed.IsValid) StatusStates.Add(parsed.Value!.State);
            else InvalidStatusWrites.Add(parsed.Error!.ToString());
        };

        foreach (var dir in new[] { "/update", "/state", "/backups", "/project", "/update/runs", "/state/runs" }) Fs.CreateDirectory(dir);
        Fs.Put("/project/compose.yaml", "services: {}");

        Docker.Images[OldImage] = Image(OldImage, OldVersion, null);
        Docker.Tags[Repo + ":nightly"] = OldImage;
        Docker.Tags[Repo + ":2026.12.1.0.1"] = OldImage;
        Docker.Registry[Repo + ":2026.12.12.0.88"] = Image(NewImage, NewVersion, NewDigest);
        Docker.Images[SelfImage] = new ImageInfo(SelfImage, [], [], new Dictionary<string, string>());

        Docker.Containers[AppId] = new FakeDocker.Container
        {
            Id = AppId, Project = "klarix", Service = "klarix", ConfigImage = Repo + ":nightly", ImageId = OldImage, Created = Clock.UtcNow.AddDays(-30),
            Labels = new()
            {
                ["com.docker.compose.project.working_dir"] = "/srv/klarix",
                ["com.docker.compose.project.config_files"] = "/srv/klarix/compose.yaml",
            },
            Mounts = [new MountInfo("volume", "/var/lib/docker/volumes/klarix_data/_data", "/data", "klarix_data"),
                      new MountInfo("volume", "/var/lib/docker/volumes/klarix_update/_data", "/update", "klarix_update")],
            Env = new() { ["DB_HOST"] = "postgres", ["DB_NAME"] = "klarix", ["DB_PASSWORD"] = Password },
        };
        Docker.Containers[SelfId] = new FakeDocker.Container
        {
            Id = SelfId, Project = "klarix", Service = "updater", ConfigImage = "ghcr.io/sushiflux/klarix-updater:nightly", ImageId = SelfImage,
            Mounts = [new MountInfo("bind", "/srv/klarix", "/project", null),
                      new MountInfo("bind", "/var/run/docker.sock", "/var/run/docker.sock", null),
                      new MountInfo("volume", "/var/lib/docker/volumes/klarix_updater_state/_data", "/state", "klarix_updater_state")],
        };
        // The database service of the project (official PostgreSQL 18+ image layout: PGDATA in a versioned sub-folder).
        Docker.Containers[DbId] = new FakeDocker.Container
        {
            Id = DbId, Project = "klarix", Service = "postgres", ConfigImage = "postgres:19", ImageId = DbImage,
            Mounts = [new MountInfo("volume", "/var/lib/docker/volumes/klarix_postgres_data/_data", "/var/lib/postgresql", "klarix_postgres_data")],
            Env = new() { ["PGDATA"] = "/var/lib/postgresql/19/docker", ["POSTGRES_PASSWORD"] = Password },
        };
        Docker.ComposeConfig = new ComposeServiceConfig([new ComposeMount("volume", "klarix_data", "/data"), new ComposeMount("volume", "klarix_update", "/update")]);
        // The updater service as Compose plans it: the same socket the running updater has (a project where DOCKER_SOCKET fits).
        Docker.ComposeConfigByService["updater"] = new ComposeServiceConfig([new ComposeMount("bind", "/var/run/docker.sock", "/var/run/docker.sock")]);

        Probe.Versions[OldImage] = new AppVersion(OldVersion, "v2026.12.1", "nightly");
        Probe.Versions[NewImage] = new AppVersion(NewVersion, "v2026.12.12", "nightly");

        Source_.Add("v2026.12.12.0.88-nightly", "v2026.12.1.0.1-nightly", "v2026.11.9");

        Db.Dbs["postgres"] = new FakeDatabase.Db();
        Db.Dbs["klarix"] = new FakeDatabase.Db
        {
            Rows = new() { ["public.Accounts"] = 4, ["public.Transactions"] = 37, ["public.__EFMigrationsHistory"] = 2 },
            Migrations = ["20261101000000_Initial", "20261120000000_Budgets"],
        };
    }

    public static ImageInfo Image(string id, string version, string? digest, string source = Source) =>
        new(id, [], digest is null ? [] : [Repo + "@" + digest],
            new Dictionary<string, string> { ["org.opencontainers.image.version"] = version.TrimStart('v'), ["org.opencontainers.image.source"] = source });

    public UpdaterServices Services()
    {
        var log = new RunLog(Fs, Clock, Options, Stdout);
        return new UpdaterServices(Options, Docker, Db, Source_, Probe, Fs, Clock, log, Hostname,
            () => new OwnIdentity("1000", "1000", ["998"]));
    }

    public UpdateRequest Request(string? id = null, string from = OldVersion, string target = NewVersion, string channel = "nightly", DateTime? at = null) =>
        new(1, id ?? UpdateProtocol.NewRequestId(), "update", from, target, channel, at ?? Clock.UtcNow, new UpdateRequester(1, "admin"));

    public void WriteRequest(UpdateRequest request) => Fs.Put("/update/request.json", UpdateProtocol.Serialize(request));

    // The new version runs a migration and changes data when it starts (as a real start does).
    public void NewVersionMigrates() => Docker.OnComposeUp = c =>
    {
        if (c.ImageId != NewImage) return;
        var db = Db.Dbs["klarix"];
        db.Migrations.Add("20261212000000_UpdateE2eMarker");
        db.Rows["public.E2eMarker"] = 1;
        db.Rows["public.Transactions"] += 5;
        db.Schema = "schema-v2";
    };

    public string RunLog(string runId) => Fs.Text($"/state/runs/{runId}/run.log") ?? "";

    public UpdateRunStatus? PublicStatus()
    {
        var text = Fs.Text("/update/status.json");
        return text is null ? null : UpdateProtocol.ParseStatus(text).Value;
    }

    public string ChannelTagTarget => Docker.Tags[Repo + ":nightly"];
}
