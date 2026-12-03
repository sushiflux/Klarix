using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Klarix.Api.Desktop;
using Klarix.Api.Hosting;
using Klarix.Api.Security;
using Klarix.Api.Tests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Desktop;

// Desktop-mode apps start a real Kestrel server on 127.0.0.1, install the process-wide FinTS egress proxy and some tests
// set environment variables of this process: they run alone, after all parallel tests.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DesktopCollection
{
    public const string Name = "DesktopMode";
}

// The real Klarix server built exactly as the Windows program builds it (KlarixHost.BuildAsync with Edition = Desktop), on a
// throwaway data folder and a free loopback port, with a fake program behind IDesktopHost. Nothing of the developer's data
// folder is touched.
public class DesktopApp : IAsyncLifetime
{
    public const string AdminUser = "fenster-admin";
    public static readonly string AdminPassword = TestSecrets.Password();
    public static readonly string UserPassword = TestSecrets.Password();

    private readonly TempDir _data = new();
    private readonly TempDir _frontend = new();
    private string? _adminToken;

    public string DataPath => _data.Path;
    public string FrontendPath => _frontend.Path;
    public int Port { get; } = FreePort();
    public string AccessToken { get; } = TestSecrets.Hex(32);
    public FakeDesktopHost Host { get; } = new();
    public WebApplication App { get; private set; } = null!;
    public ConcurrentQueue<(LogLevel Level, string Category, string Message)> Logs { get; } = new();

    public string Origin => $"http://127.0.0.1:{Port}";

    // Lets a subclass put files into the data folder before the start or change the settings.
    protected virtual void BeforeStart(string dataPath) { }

    // What the program passes as command-line arguments (always ignored in desktop mode).
    protected virtual string[] Args => [];

    protected virtual DesktopHostSettings Settings() => new()
    {
        DataDirectory = DataPath,
        FrontendPath = FrontendPath,
        Port = Port,
        AccessToken = AccessToken,
        BuildChannel = "nightly",
        InstallationChannel = "nightly",
        EncryptionKey = TestConfig.RandomSecret(),
        JwtSecret = TestConfig.RandomSecret(),
        Host = Host,
        ConfigureLogging = logging => logging.AddProvider(new QueueLoggerProvider(Logs)),
    };

    public virtual async ValueTask InitializeAsync()
    {
        File.WriteAllText(Path.Combine(FrontendPath, "index.html"), "<!doctype html><title>Klarix</title>");
        BeforeStart(DataPath);
        App = await KlarixHost.BuildAsync(new KlarixHostOptions { Edition = KlarixEdition.Desktop, Desktop = Settings() }, Args,
            TestContext.Current.CancellationToken);
        await App.StartAsync(TestContext.Current.CancellationToken);
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (App is not null)
        {
            await App.StopAsync(CancellationToken.None);
            await App.DisposeAsync();
        }
        _data.Dispose();
        _frontend.Dispose();
        GC.SuppressFinalize(this);
    }

    private static int _sourceCounter;

    // A loopback address nobody used before in this test run (127.1.x.y).
    public static string NextSourceAddress()
    {
        var n = Interlocked.Increment(ref _sourceCounter);
        return $"127.1.{n / 250 % 250}.{n % 250 + 1}";
    }

    public static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    // A client like the program window: exact Host, the window cookie and the CSRF header. Cookies are sent by hand (the
    // tests decide exactly what goes out). `sourceAddress` is another loopback address (127.x.y.z) the connection comes from:
    // the rate limits count per client address, and every request from one address shares one budget, so a test that needs
    // its own budget picks its own address (still loopback, so the window guard lets it in).
    public HttpClient Client(string? bearer = null, bool windowCookie = true, bool csrf = true, string? extraCookie = null, string? sourceAddress = null)
    {
        var handler = new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false, UseProxy = false };
        if (sourceAddress is not null)
        {
            var source = IPAddress.Parse(sourceAddress);
            handler.ConnectCallback = async (context, cancellationToken) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    socket.Bind(new IPEndPoint(source, 0));
                    await socket.ConnectAsync(context.DnsEndPoint, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            };
        }
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(Origin),
        };
        var cookies = new List<string>();
        if (windowCookie) cookies.Add($"{DesktopGuard.CookieName}={AccessToken}");
        if (extraCookie is not null) cookies.Add(extraCookie);
        if (cookies.Count > 0) client.DefaultRequestHeaders.Add("Cookie", string.Join("; ", cookies));
        if (csrf) client.DefaultRequestHeaders.Add(RequestHardening.CsrfHeaderName, RequestHardening.CsrfHeaderValue);
        if (bearer is not null) client.DefaultRequestHeaders.Authorization = new("Bearer", bearer);
        return client;
    }

    // The first administrator through the real setup endpoint, without a setup code (once per app).
    public async Task<string> AdminTokenAsync()
    {
        if (_adminToken is not null) return _adminToken;
        using var client = Client();
        var response = await client.PostAsJsonAsync("/api/auth/setup",
            new { username = AdminUser, password = AdminPassword, displayName = "Fenster Admin" }, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"setup failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return _adminToken = (await response.JsonAsync()).GetProperty("token").GetString()!;
    }

    public async Task<string> StepUpAsync(string bearer, string password, string? code = null, string? sourceAddress = null)
    {
        using var client = Client(bearer, sourceAddress: sourceAddress);
        var response = await client.PostAsJsonAsync("/api/auth/step-up", new { password, code }, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.JsonAsync()).GetProperty("stepUpToken").GetString()!;
    }

    // The administrator's client on an address of its own (its own rate-limit budget). With `stepUp` it carries a fresh step-up token, the
    // password re-check that the sensitive actions (installing an update, user management) need.
    public async Task<HttpClient> AdminClientAsync(bool stepUp = true)
    {
        var admin = await AdminTokenAsync();
        var address = NextSourceAddress();
        var client = Client(admin, sourceAddress: address);
        if (stepUp) client.DefaultRequestHeaders.Add(StepUpService.HeaderName, await StepUpAsync(admin, AdminPassword, sourceAddress: address));
        return client;
    }

    // A normal user created by the administrator through the user management.
    public async Task<int> CreateUserAsync(string username, string role = "Benutzer")
    {
        var admin = await AdminTokenAsync();
        var stepUp = await StepUpAsync(admin, AdminPassword);
        using var client = Client(admin);
        client.DefaultRequestHeaders.Add(StepUpService.HeaderName, stepUp);
        var response = await client.PostAsJsonAsync("/api/users",
            new { username, password = UserPassword, displayName = username, email = "", role, mustChangePassword = false },
            TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"creating {username} failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        return (await response.JsonAsync()).GetProperty("id").GetInt32();
    }

    public async Task<(string Token, HttpResponseMessage Response)> LoginAsync(string username, string password)
    {
        using var client = Client();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password }, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"login of {username} failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        var body = await response.JsonAsync();
        return (body.TryGetProperty("token", out var token) ? token.GetString()! : "", response);
    }

    public bool LogContains(string text) => Logs.Any(l => l.Message.Contains(text, StringComparison.Ordinal));

    private sealed class QueueLoggerProvider(ConcurrentQueue<(LogLevel, string, string)> sink) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new QueueLogger(sink, categoryName);
        public void Dispose() { }
    }

    private sealed class QueueLogger(ConcurrentQueue<(LogLevel, string, string)> sink, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            sink.Enqueue((logLevel, category, formatter(state, exception) + (exception is null ? "" : " " + exception)));
    }
}

// The Windows program as the backend sees it: records what it was asked to do, can be told to fail.
public sealed class FakeDesktopHost : IDesktopHost
{
    private readonly object _gate = new();
    private bool _autostart;

    public DesktopUpdateSupport UpdateSupport { get; set; } = DesktopUpdateSupport.NotInstalled;
    public bool BlockedByWindows { get; set; }
    public bool Fail { get; set; }
    public List<DesktopTarget> Opened { get; } = [];

    // ── Updates: records what the backend asked, and does what the test scripted ──

    // Every package the backend asked for, in order.
    public List<DesktopUpdateTarget> Prepared { get; } = [];

    // What the next PrepareUpdateAsync calls do, in order; once the script is used up a call just succeeds. A step may wait
    // (a TaskCompletionSource), report progress, or throw.
    public Queue<Func<DesktopUpdateTarget, IProgress<DesktopDownloadProgress>, CancellationToken, Task>> PrepareScript { get; } = new();

    public int CloseAndApplyCalls { get; private set; }
    public Exception? CloseAndApplyFailure { get; set; }

    // Runs inside CloseAndApplyUpdate (to check what happened before it).
    public Action? OnCloseAndApply { get; set; }

    public bool ApplyOnExit { get; private set; }
    public List<bool> ApplyOnExitCalls { get; } = [];
    public Exception? ApplyOnExitFailure { get; set; }

    public Task PrepareUpdateAsync(DesktopUpdateTarget target, IProgress<DesktopDownloadProgress> progress, CancellationToken ct)
    {
        Func<DesktopUpdateTarget, IProgress<DesktopDownloadProgress>, CancellationToken, Task>? step;
        lock (_gate)
        {
            Prepared.Add(target);
            PrepareScript.TryDequeue(out step);
        }
        return step is null ? Task.CompletedTask : step(target, progress, ct);
    }

    public void CloseAndApplyUpdate()
    {
        OnCloseAndApply?.Invoke();
        if (CloseAndApplyFailure is { } failure) throw failure;
        lock (_gate) CloseAndApplyCalls++;
    }

    // Runs inside SetApplyUpdateOnExit before the flag changes (to hold a call back while another one overtakes it).
    public Action<bool>? OnApplyOnExit { get; set; }

    public void SetApplyUpdateOnExit(bool on)
    {
        OnApplyOnExit?.Invoke(on);
        if (ApplyOnExitFailure is { } failure) throw failure;
        lock (_gate)
        {
            ApplyOnExit = on;
            ApplyOnExitCalls.Add(on);
        }
    }

    public AutostartState GetAutostart()
    {
        lock (_gate) return new AutostartState(_autostart, BlockedByWindows);
    }

    public void SetAutostart(bool enabled)
    {
        if (Fail) throw new IOException("Simulated registry failure.");
        lock (_gate) _autostart = enabled;
    }

    public void Open(DesktopTarget target)
    {
        if (Fail) throw new IOException("Simulated Explorer failure.");
        lock (_gate) Opened.Add(target);
    }
}
