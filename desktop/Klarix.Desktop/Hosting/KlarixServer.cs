using System.Net.Sockets;
using System.Security.Cryptography;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Desktop;
using Klarix.Api.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Klarix.Desktop.Hosting;

/// <summary>Everything the launcher needs to build the in-process server for one run.</summary>
internal sealed record ServerStartOptions(
    DesktopPaths Paths,
    DesktopOptions Options,
    string BuildChannel,
    string InstallationChannel,
    DesktopHostBridge Host,
    ISecretProtector Protector,
    Uri? TestUpdateSource = null);

/// <summary>Starts <see cref="KlarixHost"/> in the desktop edition: the Klarix server inside this process, on 127.0.0.1 only.</summary>
internal sealed class KlarixServerLauncher(ServerStartOptions start) : IServerLauncher
{
    private const int PortAttempts = 5;

    public async Task<IProgramServer> StartAsync(IProgress<StartStage> progress, CancellationToken ct)
    {
        progress.Report(StartStage.StartingServer);
        var secrets = SecretsStore.LoadOrCreate(start.Paths.SecretsFile, start.Protector);
        // The stable port belongs to a normal run; a development run uses the fixed one the Vite proxy knows
        var choice = start.Options.Dev ? null : DesktopPort.Choose(start.Paths.DataDirectory);

        for (var attempt = 1; ; attempt++)
        {
            var port = start.Options.Dev ? DesktopOptions.DevServerPort : (attempt == 1 ? choice!.Port : DesktopPort.FreeLoopbackPort());
            // 32 random bytes, 64 hex characters: new at every start, never logged, never written to a file
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            WebApplication? app = null;
            try
            {
                progress.Report(StartStage.PreparingDatabase);
                var settings = new DesktopHostSettings
                {
                    DataDirectory = start.Paths.DataDirectory,
                    FrontendPath = Path.Combine(AppContext.BaseDirectory, "wwwroot"),
                    Port = port,
                    AccessToken = token,
                    BuildChannel = start.BuildChannel,
                    InstallationChannel = start.InstallationChannel,
                    EncryptionKey = secrets.EncryptionKey,
                    PreviousEncryptionKey = secrets.PreviousEncryptionKey,
                    DevFrontendPort = start.Options.Dev ? DesktopOptions.DevVitePort : null,
                    Host = start.Host,
                    ConfigureLogging = DesktopLog.Sink is { } sink ? logging => logging.AddProvider(new FileLoggerProvider(sink)) : null,
                    JwtSecret = secrets.JwtSecret,
                    TestUpdateSource = start.TestUpdateSource,
                };
                // Build checks and migrates the database: not on the UI thread
                app = await Task.Run(() => KlarixHost.BuildAsync(new KlarixHostOptions { Edition = KlarixEdition.Desktop, Desktop = settings }, [], ct), ct);
                await app.StartAsync(ct);
                // Next to foreign files (standard or development folder, or put there since the start) nothing is handed down: the files the database engine just created are protected here
                DataFolderProtection.Apply(start.Paths, announce: false);
                DesktopLog.Info($"Server läuft auf http://127.0.0.1:{port} (Datenordner {start.Paths.DataDirectory}).");
                if (choice is not null && DesktopPort.Remember(start.Paths.DataDirectory, port, choice.Stored) is var (line, warning))
                {
                    if (warning) DesktopLog.Warn(line);
                    else DesktopLog.Info(line);
                }

                var baseUri = new Uri($"http://127.0.0.1:{port}/");
                var server = new KlarixServer(app, baseUri, start.Options.Dev ? new Uri($"http://127.0.0.1:{DesktopOptions.DevVitePort}/") : baseUri, token);
                var health = await Readiness.WaitForOkAsync(new Uri(baseUri, "api/health"), TimeSpan.FromSeconds(30), ct);
                if (health is not null)
                {
                    await server.StopAsync();
                    throw new HostException(HostErrorCode.ServerStartFailed, $"{baseUri}api/health antwortet nicht: {health}");
                }
                if (start.Options.Dev)
                {
                    var vite = await Readiness.WaitForOkAsync(new Uri(server.WindowOrigin, "api/health"), TimeSpan.FromSeconds(60), ct);
                    if (vite is not null)
                    {
                        await server.StopAsync();
                        throw new HostException(HostErrorCode.ServerStartFailed,
                            $"Entwicklung: Der Vite-Server auf Port {DesktopOptions.DevVitePort} antwortet nicht (npm run dev in frontend/ starten): {vite}");
                    }
                }
                return server;
            }
            catch (HostException)
            {
                throw;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                if (app is not null) await DisposeQuietly(app);
                throw;
            }
            catch (Exception ex) when (!start.Options.Dev && attempt < PortAttempts && IsAddressInUse(ex))
            {
                // Someone took the free port between the check and the bind: pick another one
                DesktopLog.Warn($"Port {port} wurde in der Zwischenzeit belegt, neuer Versuch ({attempt}/{PortAttempts}).");
                if (app is not null) await DisposeQuietly(app);
            }
            catch (Exception ex)
            {
                if (app is not null) await DisposeQuietly(app);
                throw new HostException(HostErrorCode.ServerStartFailed, (ex is KlarixStartupException { Code: "database.refused" } ? UsedByAnotherCopy(start.Paths.DataDirectory) : null) ?? Describe(ex), ex);
            }
        }
    }

    /// <summary>The refusals of the backend carry their own stable code and a written cause; everything else shows the exception's type and message.</summary>
    internal static string Describe(Exception ex) =>
        ex is KlarixStartupException known ? $"{known.Code}: {known.Message}" : $"{ex.GetType().Name}: {ex.Message}";

    /// <summary>
    /// The cause in plain words when another running Klarix holds the data folder, else null. The server only answers "refused, see the log" then,
    /// and a second start that found nobody to hand over to must tell the user why it ends.
    /// </summary>
    internal static string? UsedByAnotherCopy(string dataDirectory)
    {
        using var probe = new SingleInstanceLock(new DatabaseLocation(dataDirectory));
        try
        {
            return File.Exists(probe.Path) && !probe.TryAcquire()
                ? $"Klarix läuft schon und nutzt den Datenordner {dataDirectory}. Je Datenordner kann nur ein Klarix laufen: das andere Fenster benutzen oder beenden (im Task-Manager „Klarix“) und dann neu starten."
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task DisposeQuietly(WebApplication app)
    {
        try { await app.DisposeAsync(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { DesktopLog.Warn($"Server konnte nach dem Fehler nicht freigegeben werden: {ex.Message}"); }
    }

    private static bool IsAddressInUse(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException!)
        {
            if (e is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse }) return true;
            if (e.InnerException is null) break;
        }
        return false;
    }
}

/// <summary>The running in-process server.</summary>
internal sealed class KlarixServer : IProgramServer
{
    private readonly WebApplication _app;
    private bool _stopped;

    internal KlarixServer(WebApplication app, Uri baseUri, Uri windowOrigin, string token)
    {
        _app = app;
        BaseUri = baseUri;
        WindowOrigin = windowOrigin;
        Token = token;
        // A stop the window did not ask for (a background service failed): the window must say so instead of showing a dead UI
        app.Lifetime.ApplicationStopping.Register(() =>
        {
            if (_stopped) return;
            DesktopLog.Error("Der interne Server wurde unerwartet beendet.");
            StoppedUnexpectedly?.Invoke();
        });
    }

    public event Action? StoppedUnexpectedly;

    public Uri BaseUri { get; }

    public Uri WindowOrigin { get; }

    public string Token { get; }

    /// <summary>The server's services (the smoke test looks at the egress proxy).</summary>
    internal IServiceProvider Services => _app.Services;

    public void NotifyWindowShown()
    {
        try
        {
            // Not awaited by the backend: the first check runs in the background
            _app.Services.GetService<DesktopUpdateCoordinator>()?.WindowShown();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            DesktopLog.Warn($"Die Update-Prüfung konnte nach dem Öffnen des Fensters nicht angestoßen werden: {ex.Message}");
        }
    }

    public async Task StopAsync()
    {
        if (_stopped) return;
        _stopped = true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await _app.StopAsync(timeout.Token);
            DesktopLog.Info("Server beendet.");
        }
        catch (OperationCanceledException)
        {
            DesktopLog.Warn("Der Server hat sich nicht innerhalb von 60 Sekunden beendet.");
        }
        finally
        {
            await _app.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
