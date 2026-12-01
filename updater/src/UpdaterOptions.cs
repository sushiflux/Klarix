using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Klarix.Api.Versioning;

namespace Klarix.Updater;

// Everything the updater is configured with, read once at start from the environment (FromEnvironment)
// or built directly by the tests. Folders are fixed in the image (/update, /state, /backups, /project).
public sealed partial record UpdaterOptions
{
    public string UpdateDir { get; init; } = "/update";
    public string StateDir { get; init; } = "/state";
    public string BackupDir { get; init; } = "/backups";
    public string ProjectDir { get; init; } = "/project";
    // Where the reboot probe container sees the host's /run.
    public string HostRunMount { get; init; } = "/hostrun";
    public string DockerSocket { get; init; } = "/var/run/docker.sock";
    // The executable inside the updater image (the probe and the self-update helper start it directly).
    public string ProgramPath { get; init; } = "/app/klarix-updater";

    // The Compose service of the app (KLARIX_SERVICE).
    public string AppService { get; init; } = "klarix";
    public int AppPort { get; init; } = 80;

    // GitHub "owner/name" of the releases (UPDATE_REPOSITORY) and the API address (UPDATE_API_BASE).
    public string Repository { get; init; } = ReleaseOffers.DefaultRepository;
    public string ApiBase { get; init; } = "https://api.github.com";
    public bool AllowHttpSource { get; init; }
    // The image the app runs (UPDATER_IMAGE_REPOSITORY; default ghcr.io/<repository in lower case>).
    public string ImageRepository { get; init; } = ReleaseOffers.ImageOf(ReleaseOffers.DefaultRepository);
    // org.opencontainers.image.source every pulled image must carry.
    public string ExpectedImageSource => "https://github.com/" + Repository;

    public TimeSpan HealthTimeout { get; init; } = TimeSpan.FromSeconds(300);
    public TimeSpan StabilityWindow { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan RequestPollInterval { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan ReadinessInterval { get; init; } = TimeSpan.FromMinutes(5);

    // The database (PGDATABASE) and the maintenance database the renames are run from.
    public string Database { get; init; } = "klarix";
    public string MaintenanceDatabase { get; init; } = "postgres";
    // PG* variables handed to the PostgreSQL tools only (PGHOST, PGPORT, PGUSER, PGPASSWORD, PGSSL*).
    public IReadOnlyDictionary<string, string> DatabaseEnvironment { get; init; } = new Dictionary<string, string>();
    // Variables handed to docker (PATH, HOME, DOCKER_CONFIG, DOCKER_HOST); never a database variable.
    public IReadOnlyDictionary<string, string> DockerEnvironment { get; init; } = DefaultDockerEnvironment();

    // The updater's own build: version.txt next to the program plus KLARIX_CHANNEL.
    public string OwnVersion { get; init; } = "v2000.1.0";
    public BuildChannel OwnChannel { get; init; } = BuildChannel.Release;

    public int KeepRuns { get; init; } = 20;
    public int KeepSuccessfulDumps { get; init; } = 3;

    // Secrets that must never appear in a log line or a status detail (scrubbed as a second line of defence).
    public IReadOnlyList<string> Secrets { get; init; } = [];

    // Problems found while reading the environment; the updater logs them and reports "not ready".
    public string? ConfigurationError { get; init; }

    public string LockPath => Join(StateDir, "lock");
    public string RunsDir => Join(StateDir, UpdateProtocol.RunsDirectoryName);
    public string SeenIdsPath => Join(StateDir, "seen-ids");
    public string RequestPath => Join(UpdateDir, UpdateProtocol.RequestFileName);
    public string StatusPath => Join(UpdateDir, UpdateProtocol.StatusFileName);
    public string HeartbeatPath => Join(UpdateDir, UpdateProtocol.HeartbeatFileName);
    public string PublicRunsDir => Join(UpdateDir, UpdateProtocol.RunsDirectoryName);
    public string RollbackDatabase => Database + "_rollback";

    // Container paths are POSIX paths whatever the host of a test run is.
    private static string Join(string dir, string name) => dir.TrimEnd('/') + "/" + name;

    // A database name the updater can safely quote and extend with "_rollback" / "_failed_<14 digits>"
    // within PostgreSQL's 63 characters.
    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,39}\z", RegexOptions.CultureInvariant)]
    internal static partial Regex DatabaseNamePattern();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9_-]{0,62}\z", RegexOptions.CultureInvariant)]
    internal static partial Regex ServiceNamePattern();

    // An image repository without tag: registry host (optionally with port) and lower-case path.
    [GeneratedRegex(@"\A[a-z0-9.-]+(?::[0-9]{1,5})?(?:/[a-z0-9._-]+)+\z", RegexOptions.CultureInvariant)]
    internal static partial Regex ImageRepositoryPattern();

    public static Dictionary<string, string> DefaultDockerEnvironment() => new()
    {
        ["PATH"] = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin",
        ["HOME"] = "/tmp",
        ["DOCKER_CONFIG"] = "/tmp/.docker",
    };

    public static UpdaterOptions FromEnvironment(Func<string, string?> env, string programDirectory)
    {
        var problems = new List<string>();

        var service = Trimmed(env("KLARIX_SERVICE")) ?? "klarix";
        if (!ServiceNamePattern().IsMatch(service)) { problems.Add("KLARIX_SERVICE"); service = "klarix"; }

        var repository = ReleaseOffers.ResolveRepository(Trimmed(env("UPDATE_REPOSITORY")));
        var allowHttp = ReleaseOffers.IsHttpSourceSwitchOn(env("KLARIX_UPDATE_SOURCE_ALLOW_HTTP"));
        var apiBase = ResolveApiBase(Trimmed(env("UPDATE_API_BASE")), allowHttp);

        var imageRepository = Trimmed(env("UPDATER_IMAGE_REPOSITORY")) ?? ReleaseOffers.ImageOf(repository);
        if (!ImageRepositoryPattern().IsMatch(imageRepository)) { problems.Add("UPDATER_IMAGE_REPOSITORY"); imageRepository = ReleaseOffers.ImageOf(repository); }

        var timeout = TimeSpan.FromSeconds(300);
        if (Trimmed(env("UPDATER_HEALTH_TIMEOUT")) is { } t)
        {
            if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds is >= 30 and <= 3600)
                timeout = TimeSpan.FromSeconds(seconds);
            else problems.Add("UPDATER_HEALTH_TIMEOUT");
        }

        var database = Trimmed(env("PGDATABASE"));
        if (database is null || !DatabaseNamePattern().IsMatch(database)) { problems.Add("PGDATABASE"); database = "klarix"; }

        var dbEnv = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PATH"] = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin",
            ["HOME"] = "/tmp",
            ["PGAPPNAME"] = "klarix-updater",
            ["PGCONNECT_TIMEOUT"] = "10",
        };
        foreach (var name in new[] { "PGHOST", "PGPORT", "PGUSER", "PGPASSWORD", "PGSSLMODE", "PGSSLROOTCERT", "PGSSLCERT", "PGSSLKEY" })
            if (Trimmed(env(name)) is not null) dbEnv[name] = env(name)!;
        if (!dbEnv.ContainsKey("PGUSER")) problems.Add("PGUSER");

        var dockerEnv = DefaultDockerEnvironment();
        if (Trimmed(env("DOCKER_HOST")) is { } dockerHost) dockerEnv["DOCKER_HOST"] = dockerHost;

        var channel = (Trimmed(env("KLARIX_CHANNEL")) ?? "").ToLowerInvariant() switch
        {
            "nightly" => BuildChannel.Nightly,
            "beta" => BuildChannel.Beta,
            _ => BuildChannel.Release,
        };
        var ownVersion = ReadOwnVersion(Path.Combine(programDirectory, "version.txt"), channel);
        if (ownVersion is null) { problems.Add("version.txt"); ownVersion = channel == BuildChannel.Release ? "v2000.1.0" : "v2000.1.0.0.0"; }

        var secrets = new List<string>();
        if (env("PGPASSWORD") is { Length: >= 4 } password) secrets.Add(password);

        return new UpdaterOptions
        {
            AppService = service,
            Repository = repository,
            ApiBase = apiBase,
            AllowHttpSource = allowHttp,
            ImageRepository = imageRepository,
            HealthTimeout = timeout,
            Database = database,
            DatabaseEnvironment = dbEnv,
            DockerEnvironment = dockerEnv,
            OwnVersion = ownVersion,
            OwnChannel = channel,
            Secrets = secrets,
            ConfigurationError = problems.Count == 0 ? null : string.Join(", ", problems),
        };
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // The same rule as the app, one shared function: https, or plain http to a loopback address; any other
    // http address only with the test switch KLARIX_UPDATE_SOURCE_ALLOW_HTTP=1; no user info, no query.
    // Anything else falls back to GitHub.
    public static string ResolveApiBase(string? configured, bool allowHttp) => ReleaseOffers.ResolveApiBase(configured, allowHttp);

    // version.txt: line 1 the release version, line 2 the five-segment id. A release build reports line 1.
    public static string? ReadOwnVersion(string path, BuildChannel channel)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var lines = File.ReadAllLines(path);
            var line = channel == BuildChannel.Release ? (lines.Length > 0 ? lines[0] : null) : (lines.Length > 1 ? lines[1] : null);
            line = line?.Trim();
            return ReleaseOffers.IsVersionString(line, channel) ? line : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
