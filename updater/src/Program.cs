using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Klarix.Api.Versioning;
using Klarix.Updater.Database;
using Klarix.Updater.Docker;
using Klarix.Updater.Health;
using Klarix.Updater.Infrastructure;
using Klarix.Updater.Release;
using Klarix.Updater.Run;

namespace Klarix.Updater;

// Commands (the image's entrypoint passes them on):
//   run            the service: recovery, heartbeat, request polling (default)
//   healthcheck    exit 0 when the heartbeat file is fresh (Docker HEALTHCHECK)
//   probe-reboot   exit 10 when the host's /run (mounted at /hostrun) flags a pending reboot, else 0
//   self-replace   helper of the self-update (started by the updater itself, see SelfUpdate)
//   db <verb> ...  helper for the app's SQLite file (started by the updater itself, see SqliteFileStore and DataCommand)
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var command = args.Length == 0 ? "run" : args[0];
        var rest = args.Skip(1).ToList();
        var options = UpdaterOptions.FromEnvironment(Environment.GetEnvironmentVariable, AppContext.BaseDirectory);
        try
        {
            return command switch
            {
                "run" when rest.Count == 0 => await RunAsync(options).ConfigureAwait(false),
                "healthcheck" when rest.Count == 0 => HealthCheck(new LocalFileSystem(), options, DateTime.UtcNow),
                "probe-reboot" when rest.Count == 0 => ProbeReboot(options.HostRunMount),
                "self-replace" => await SelfReplaceAsync(options, rest).ConfigureAwait(false),
                "db" => DataCommand.Run(rest, new SqliteFiles(DataMounts.HelperDataDir, DataMounts.HelperBackupDir), Console.Out),
                _ => Usage(),
            };
        }
        catch (Exception ex)
        {
            // Last line of defence: one line, no stack trace with environment details.
            Console.Error.WriteLine(RunLog.Prefix + "FEHLER: " + Text.Line(ex.GetType().Name + ": " + ex.Message));
            return 1;
        }
    }

    private static int Usage()
    {
        Console.Error.WriteLine(RunLog.Prefix + "Aufruf: klarix-updater [run | healthcheck | probe-reboot | self-replace ... | db ...]");
        return 2;
    }

    public static UpdaterServices BuildServices(UpdaterOptions options, TextWriter stdout)
    {
        var fs = new LocalFileSystem();
        var clock = new SystemClock();
        var runner = new ProcessRunner();
        var log = new RunLog(fs, clock, options, stdout);
        var handler = new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 3, UseCookies = false, UseProxy = false };
        var probeHandler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
        var docker = new DockerCli(runner, options.DockerEnvironment);
        return new UpdaterServices(
            options,
            docker,
            new SqliteFileStore(docker, options),
            new ReleaseSource(handler, options.ApiBase, options.Repository),
            new AppProbe(probeHandler, options.AppService, options.AppPort),
            fs, clock, log, Environment.MachineName, ReadIdentity);
    }

    private static async Task<int> RunAsync(UpdaterOptions options)
    {
        using var cts = new CancellationTokenSource();
        using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx => { ctx.Cancel = true; cts.Cancel(); });
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, ctx => { ctx.Cancel = true; cts.Cancel(); });
        var services = BuildServices(options, Console.Out);
        await new UpdaterService(services).RunAsync(cts.Token).ConfigureAwait(false);
        return 0;
    }

    // Healthy = the heartbeat file is valid and fresh (younger than 90 s).
    public static int HealthCheck(IFileSystem fs, UpdaterOptions options, DateTime nowUtc)
    {
        try
        {
            if (!fs.FileExists(options.HeartbeatPath)) return 1;
            var parsed = UpdateProtocol.ParseHeartbeat(fs.ReadAllBytes(options.HeartbeatPath, UpdateProtocol.MaxHeartbeatBytes));
            return parsed.IsValid && UpdateProtocol.IsFresh(parsed.Value!, nowUtc) ? 0 : 1;
        }
        catch (IOException) { return 1; }
        catch (UnauthorizedAccessException) { return 1; }
    }

    // Debian and Ubuntu create /var/run/reboot-required (= /run/reboot-required) when an update needs a reboot.
    public static int ProbeReboot(string hostRun) =>
        File.Exists(Path.Combine(hostRun, "reboot-required")) ? Preflight.RebootPendingExitCode : 0;

    private static async Task<int> SelfReplaceAsync(UpdaterOptions options, IReadOnlyList<string> args)
    {
        var parsed = SelfReplace.Parse(args);
        if (parsed is null) return Usage();
        var docker = new DockerCli(new ProcessRunner(), options.DockerEnvironment);
        return await new SelfReplace(docker, new LocalFileSystem(), new SystemClock(), Console.Out).RunAsync(parsed).ConfigureAwait(false);
    }

    // uid, gid and supplementary groups of this process from /proc/self/status (Linux only).
    public static OwnIdentity? ReadIdentity()
    {
        try { return ParseIdentity(File.ReadAllText("/proc/self/status")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static OwnIdentity? ParseIdentity(string procStatus)
    {
        string? uid = null, gid = null;
        var groups = new List<string>();
        foreach (var line in procStatus.Split('\n'))
        {
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            switch (parts[0])
            {
                case "Uid:": uid = parts[1]; break;
                case "Gid:": gid = parts[1]; break;
                case "Groups:": groups.AddRange(parts.Skip(1)); break;
            }
        }
        static bool Number(string? x) => x is { Length: > 0 and <= 10 } && x.All(char.IsAsciiDigit);
        if (!Number(uid) || !Number(gid) || !groups.All(Number)) return null;
        return new OwnIdentity(uid!, gid!, groups.Where(g => g != gid).Distinct().ToList());
    }
}
