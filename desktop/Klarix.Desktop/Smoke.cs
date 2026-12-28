using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Klarix.Api.Hosting;
using Klarix.Api.Services;
using Klarix.Desktop.Hosting;
using Klarix.Desktop.Ui;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;

namespace Klarix.Desktop;

/// <summary>
/// <c>--smoke</c>: the program's self test for CI (contract 5.5), without a window. It starts the server exactly as the window does (desktop
/// edition, a free loopback port, a fresh data folder) and prints one line per check and the result; exit code 0 = everything passed,
/// 1 = something failed. The data folder is the one <c>KLARIX_DESKTOP_DATA_DIR</c> names (CI; refused when it is not Klarix's alone) or a fresh temporary one that is deleted
/// afterwards; the real <c>%LOCALAPPDATA%\SushiFlux\Klarix</c> is never touched.
/// <para>
/// A smoke run is never an installed copy, so it also proves that such a copy reports "cannot update itself" (state <c>unsupported</c>, reason
/// <c>not-installed</c>, or <c>dev</c> for a build without a channel) without reaching out to the network or crashing. It never signals "window shown", so no update check starts.
/// </para>
/// </summary>
internal static class Smoke
{
    /// <summary>The file set of contract 1.1 next to Klarix.exe (relative to the program folder).</summary>
    internal static readonly string[] ShippedFiles =
    [
        "version.txt", "CHANGELOG.md", "CHANGELOG.beta.md", "CHANGELOG.nightly.md", "LICENSE", "NOTICE", "THIRD-PARTY-NOTICES.md",
        @"wwwroot\index.html", @"wwwroot\handbuch\de\index.html", @"wwwroot\handbuch\en\index.html",
    ];

    /// <summary>The libfintx assemblies travel as separate, unmodified files (LGPL-3.0): no single-file publish, no trimming.</summary>
    internal static readonly string[] FinTsAssemblies = ["libfintx.FinTS.dll", "libfintx.Globals.dll", "libfintx.Logger.dll", "libfintx.Sepa.dll", "libfintx.Swift.dll"];

    public static async Task<int> RunAsync()
    {
        Native.AttachToParentConsole();
        var failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "OK        " : "FEHLER    ") + what);
            if (!ok) failures++;
        }

        var named = DesktopPaths.DataDirectoryOverride();
        var dataDirectory = named ?? Path.Combine(Path.GetTempPath(), $"{Brand.ProductName}-smoke-{Guid.NewGuid():N}");
        Console.WriteLine($"{Brand.ProductName} {DesktopVersion.Readable("dev")} - Smoke-Test (Datenordner: {dataDirectory})");
        IProgramServer? server = null;
        try
        {
            if (DesktopPaths.IsInsideRealDataRoot(dataDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
            {
                Check(false, $"Der Datenordner {dataDirectory} liegt im echten Datenordner - der Smoke-Test arbeitet nur auf einem eigenen Ordner");
                return Finish(failures);
            }
            if (DataFolderCheck.Run() is { } refusal)
            {
                Check(false, $"Datenordner abgelehnt, nichts verändert: {HostErrors.Code(HostErrorCode.DataFolderNotOwn)}: {Texts.DataFolderFinding(refusal).ReplaceLineEndings(" ")}");
                return Finish(failures);
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(150));
            var paths = new DesktopPaths(dataDirectory);
            DesktopLog.Init(paths.LogDirectory);
            var protection = DataFolderProtection.Apply(paths);
            paths.EnsureWritable();
            Check(true, "Datenordner ist beschreibbar");
            Check(protection != DataFolderProtection.Scope.Nothing, $"Datenordner ist gegen andere Konten und eingeschränkte Programme geschützt ({protection})");

            foreach (var file in ShippedFiles) Check(File.Exists(Path.Combine(AppContext.BaseDirectory, file)), $"Mitgelieferte Datei {file}");
            foreach (var dll in FinTsAssemblies) Check(File.Exists(Path.Combine(AppContext.BaseDirectory, dll)), $"libfintx als eigene, unveränderte Datei: {dll}");

            // The window's own pieces that need no server
            var secrets = SecretsStore.LoadOrCreate(paths.SecretsFile, new DpapiProtector());
            var again = SecretsStore.Load(paths.SecretsFile, new DpapiProtector());
            Check(secrets == again && secrets.EncryptionKey.Length >= SecretsStore.MinimumLength && secrets.JwtSecret != secrets.EncryptionKey,
                "Schlüsselspeicher klarix-secrets.dat (DPAPI) angelegt und wieder gelesen");
            var choice = DesktopPort.Choose(dataDirectory);
            Check(choice.Port is >= 1024 and <= 65535 && DesktopPort.IsFree(choice.Port), $"Freier Port {choice.Port} auf 127.0.0.1 gewählt");

            try
            {
                Console.WriteLine($"INFO      WebView2 Runtime {CoreWebView2Environment.GetAvailableBrowserVersionString()}");
            }
            catch (WebView2RuntimeNotFoundException)
            {
                Console.WriteLine("HINWEIS   Die WebView2 Runtime ist auf diesem PC nicht installiert (das Fenster würde KLX-DESK-WV-01 melden).");
            }

            // The server, started like the window starts it
            var options = new DesktopOptions(Dev: false, Smoke: true, Autostart: false);
            var host = new DesktopHostBridge(paths, InstallState.NotInstalled, new Autostart(new FileAutostartStore(paths.AutostartTestFile), () => null), developmentRun: false);
            var launcher = new KlarixServerLauncher(new ServerStartOptions(paths, options, DesktopVersion.Channel(options), "nightly", host, new DpapiProtector()));
            try
            {
                server = await launcher.StartAsync(new Progress<StartStage>(), timeout.Token);
            }
            catch (HostException ex)
            {
                Check(false, $"Server nicht gestartet: {HostErrors.Code(ex.ErrorCode)} {ex.Message}{(ex.InnerException is null ? string.Empty : $" ({ex.InnerException.GetType().Name}: {ex.InnerException.Message})")}");
            }

            if (server is not null)
            {
                Check(true, $"Server gestartet auf {server.BaseUri}");
                await ServerChecksAsync(server, paths, Check, timeout.Token);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                await server.StopAsync();
                server = null;
                Check(clock.Elapsed < TimeSpan.FromSeconds(60), $"Server sauber beendet ({clock.Elapsed.TotalSeconds:0.0} s, erlaubt 60 s)");
            }
        }
        catch (OperationCanceledException)
        {
            Check(false, "Smoke-Test abgebrochen: Der Server hat nicht innerhalb von 150 Sekunden geantwortet");
            await StopQuietlyAsync(server);
        }
        catch (HostException ex)
        {
            Check(false, $"Smoke-Test abgebrochen: {HostErrors.Code(ex.ErrorCode)}: {ex.Message}");
            await StopQuietlyAsync(server);
        }
        catch (Exception ex)
        {
            Check(false, $"Smoke-Test abgebrochen: {ex.GetType().Name}: {ex.Message}");
            await StopQuietlyAsync(server);
        }
        finally
        {
            // Only a folder this run made itself is removed; a folder CI named is CI's to clean up
            if (named is null) TryDelete(dataDirectory);
        }
        return Finish(failures);
    }

    private static async Task StopQuietlyAsync(IProgramServer? server)
    {
        if (server is null) return;
        try { await server.StopAsync(); }
        catch (Exception stopEx) { Console.WriteLine($"HINWEIS   Beenden danach: {stopEx.Message}"); }
    }

    private static int Finish(int failures)
    {
        Console.WriteLine(failures == 0 ? "Smoke-Test bestanden." : $"Smoke-Test FEHLGESCHLAGEN ({failures} Fehler).");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>The checks of contract 5.5 that talk to the server: window guard, first setup without a code, sign-in, CSRF rule, files, egress proxy.</summary>
    private static async Task ServerChecksAsync(IProgramServer server, DesktopPaths paths, Action<bool, string> check, CancellationToken ct)
    {
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false }) { BaseAddress = server.BaseUri, Timeout = TimeSpan.FromSeconds(60) };
        var cookie = $"{DesktopCookie.Name}={server.Token}";

        using (var health = await http.GetAsync("api/health", ct))
        {
            check(health.StatusCode == HttpStatusCode.OK, $"/api/health antwortet {(int)health.StatusCode}");
        }
        using (var ui = await http.GetAsync("", ct))
        {
            var type = ui.Content.Headers.ContentType?.MediaType;
            check(ui.StatusCode == HttpStatusCode.OK && type == "text/html", $"Oberfläche wird mit dem genauen Host ausgeliefert: {(int)ui.StatusCode} {type}");
        }
        using (var anonymous = await http.GetAsync("api/version", ct))
        {
            check(anonymous.StatusCode == HttpStatusCode.Forbidden, $"/api/version ohne Cookie: {(int)anonymous.StatusCode} (erwartet 403)");
        }
        using (var version = await Send(http, HttpMethod.Get, "api/version", cookie, null, null, ct))
        {
            var body = await version.Content.ReadAsStringAsync(ct);
            check(version.StatusCode == HttpStatusCode.OK && StringProperty(body, "edition") == "desktop", $"/api/version mit Cookie: {(int)version.StatusCode}, edition = {StringProperty(body, "edition")} (erwartet desktop)");
        }
        // The exact Host rule: another name for the same address is refused (DNS rebinding)
        using (var wrong = new HttpRequestMessage(HttpMethod.Get, "api/version") { Headers = { Host = $"localhost:{server.BaseUri.Port}" } })
        {
            wrong.Headers.Add("Cookie", cookie);
            using var answer = await http.SendAsync(wrong, ct);
            check(answer.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden, $"Falscher Host: {(int)answer.StatusCode} (erwartet 400 oder 403)");
        }

        // First setup without a code (only the window with the cookie reaches it), a second one is refused
        var username = "smoke";
        var password = $"Smoke-{Guid.NewGuid():N}-Aa1!";
        using (var setup = await Send(http, HttpMethod.Post, "api/auth/setup", cookie, new { username, password, displayName = "Smoke Test", setupCode = "" }, true, ct))
        {
            check(setup.StatusCode == HttpStatusCode.OK, $"Erste Einrichtung ohne Code legt den Administrator an: {(int)setup.StatusCode} (erwartet 200)");
        }
        using (var second = await Send(http, HttpMethod.Post, "api/auth/setup", cookie, new { username = "other", password, displayName = "Other", setupCode = "" }, true, ct))
        {
            check(second.StatusCode == HttpStatusCode.Conflict, $"Zweite Einrichtung wird abgelehnt: {(int)second.StatusCode} (erwartet 409)");
        }

        string? token = null;
        using (var login = await Send(http, HttpMethod.Post, "api/auth/login", cookie, new { username, password }, true, ct))
        {
            if (login.StatusCode == HttpStatusCode.OK) token = StringProperty(await login.Content.ReadAsStringAsync(ct), "token");
            check(token is not null, $"Anmeldung mit diesem Konto: {(int)login.StatusCode} (erwartet 200 mit Token)");
        }

        if (token is not null)
        {
            using (var desktop = await Send(http, HttpMethod.Get, "api/desktop", cookie, null, null, ct, token))
            {
                check(desktop.StatusCode == HttpStatusCode.OK, $"/api/desktop für den Administrator: {(int)desktop.StatusCode} (erwartet 200)");
            }
            // A copy that was not installed by the setup cannot update itself: said plainly, no network access, no crash
            using (var updates = await Send(http, HttpMethod.Get, "api/updates", cookie, null, null, ct, token))
            {
                var body = await updates.Content.ReadAsStringAsync(ct);
                var (state, reason) = DesktopUpdateState(body);
                // A build without a channel is a development build ("dev"); a published build that was not installed says "not-installed"
                var expected = DesktopVersion.Channel(new DesktopOptions(Dev: false, Smoke: true, Autostart: false)) == "dev" ? "dev" : "not-installed";
                check(updates.StatusCode == HttpStatusCode.OK && state == "unsupported" && reason == expected,
                    $"Update-Zustand einer nicht installierten Kopie: {(int)updates.StatusCode}, {state}/{reason} (erwartet unsupported/{expected})");
            }
            using (var write = await Send(http, HttpMethod.Put, "api/profile", cookie, new { displayName = "Smoke Test 2", email = "", playDashboardAnimations = true, iconPack = "classic" }, true, ct, token))
            {
                check(write.StatusCode == HttpStatusCode.OK, $"Schreiben mit dem CSRF-Header: {(int)write.StatusCode} (erwartet 200)");
            }
            using (var read = await Send(http, HttpMethod.Get, "api/profile", cookie, null, null, ct, token))
            {
                check(StringProperty(await read.Content.ReadAsStringAsync(ct), "displayName") == "Smoke Test 2", "Der geschriebene Wert wird wieder gelesen");
            }
            using (var bare = await Send(http, HttpMethod.Put, "api/profile", cookie, new { displayName = "Ohne Header", email = "", playDashboardAnimations = true, iconPack = "classic" }, false, ct, token))
            {
                check(bare.StatusCode == HttpStatusCode.Forbidden, $"Schreiben ohne CSRF-Header: {(int)bare.StatusCode} (erwartet 403)");
            }
        }

        var database = Path.Combine(paths.DataDirectory, "klarix.db");
        check(File.Exists(database), "klarix.db liegt im Datenordner");
        check(new[] { database, database + "-wal", paths.SecretsFile }.Where(File.Exists).All(IntegrityLabel.KeepsLowIntegrityOut), "Datenbank und Schlüsselspeicher sind für Programme mit niedriger Integrität gesperrt");
        check(!File.Exists(Path.Combine(paths.DataDirectory, "setup-code.txt")), "Keine setup-code.txt im Programm");
        var proxy = server is KlarixServer klarix ? klarix.Services.GetService<FinTsEgressProxy>() : null;
        check(proxy is { IsRunning: true }, "Der FinTS-Egress-Proxy läuft");
    }

    private static Task<HttpResponseMessage> Send(HttpClient http, HttpMethod method, string path, string cookie, object? body, bool? csrf, CancellationToken ct, string? bearer = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("Cookie", cookie);
        if (csrf == true) request.Headers.Add("X-Klarix-Request", "1");
        if (bearer is not null) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        return http.SendAsync(request, ct);
    }

    private static (string? State, string? Reason) DesktopUpdateState(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("desktop", out var desktop) || desktop.ValueKind != JsonValueKind.Object) return (null, null);
            string? Read(string name) => desktop.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            return (Read("state"), Read("unsupportedReason"));
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string? StringProperty(string json, string name)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void TryDelete(string directory)
    {
        // The database may still be released a moment after the server stopped
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(300);
            }
        }
        Console.WriteLine($"HINWEIS   Der temporäre Ordner konnte nicht gelöscht werden: {directory}");
    }
}
