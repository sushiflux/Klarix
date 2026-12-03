using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Klarix.Api.Desktop;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Klarix.Desktop.Tests;

/// <summary>
/// Pieces for the tests of the update path. Nothing here touches the real installation: the "installed copy" is a Velopack test locator whose
/// package folder is a temporary folder, the network is a fake downloader or a loopback server of the test, and the updater is never started.
/// </summary>
internal static class UpdateTestSupport
{
    public const string Repository = "https://github.com/owner/repo";

    // Invented versions and tags (the tag shapes are the real ones)
    public const string InstalledNightly = "2026.12.10-alpha.0.100";
    public const string TagA = "v2026.12.14.0.123-nightly";
    public const string PackA = "2026.12.14-alpha.0.123";
    public const string TagB = "v2026.12.15.0.130-nightly";
    public const string PackB = "2026.12.15-alpha.0.130";
    public const string TagRelease = "v2026.12.20";
    public const string PackRelease = "2026.12.20";

    public static string PackageName(string pack, string channel) => $"Klarix-{pack}-{channel}-full.nupkg";

    /// <summary>The target as the backend hands it to the host.</summary>
    public static DesktopUpdateTarget Target(string tag, string pack, string channel) => new(tag, channel, pack);

    public static byte[] Package(string text = "package-content") => Encoding.UTF8.GetBytes(text);

    public static byte[] Feed(string appId, string version, string fileName, byte[] package, string? sha256 = null, string type = "Full") =>
        Encoding.UTF8.GetBytes(
            "{\"Assets\":[{\"PackageId\":\"" + appId + "\",\"Version\":\"" + version + "\",\"Type\":\"" + type + "\",\"FileName\":\"" + fileName +
            "\",\"SHA1\":\"" + Convert.ToHexString(SHA1.HashData(package)) + "\",\"SHA256\":\"" + (sha256 ?? Convert.ToHexString(SHA256.HashData(package))) +
            "\",\"Size\":" + package.Length + "}]}");

    /// <summary>A fake installation: id, installed version and package folder inside a temporary folder.</summary>
    public static IVelopackLocator Locator(string appId, string installedVersion, string packagesDir)
    {
        Directory.CreateDirectory(packagesDir);
        return new TestVelopackLocator(appId, installedVersion, packagesDir);
    }
}

/// <summary>The network of the installer, replaced: serves files by name below the base address of one release, counts every request.</summary>
internal sealed class FakeDownloader(string baseUrl, IReadOnlyDictionary<string, byte[]> files) : IFileDownloader
{
    private readonly object _gate = new();

    public string Base => baseUrl;

    public List<string> Urls { get; } = [];

    /// <summary>Waits here before a file download completes (to hold a download open); null = no wait.</summary>
    public Task? Gate { get; set; }

    public int FileDownloads { get; private set; }

    public async Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers = null, double timeout = 30, CancellationToken cancelToken = default)
    {
        var bytes = Bytes(url);
        lock (_gate) FileDownloads++;
        progress(40);
        if (Gate is { } gate) await gate.WaitAsync(cancelToken);
        await File.WriteAllBytesAsync(targetFile, bytes, cancelToken);
        progress(100);
    }

    public Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30) => Task.FromResult(Bytes(url));

    public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30) => Task.FromResult(Encoding.UTF8.GetString(Bytes(url)));

    private byte[] Bytes(string url)
    {
        lock (_gate) Urls.Add(url);
        if (!url.StartsWith(baseUrl, StringComparison.Ordinal)) throw new InvalidOperationException("Unexpected URL: " + url);
        var name = Uri.UnescapeDataString(url[baseUrl.Length..]);
        return files.TryGetValue(name, out var content) ? content : throw new HttpRequestException("not found", null, HttpStatusCode.NotFound);
    }
}

/// <summary>A tiny HTTP server on 127.0.0.1 (a random port) that answers GET requests from a dictionary; for the tests of the real downloader and of the test source.</summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly object _gate = new();

    public LoopbackServer(IReadOnlyDictionary<string, byte[]> files)
    {
        Files = files;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        Address = new Uri($"http://127.0.0.1:{Port}/");
        _loop = Task.Run(AcceptAsync);
    }

    public IReadOnlyDictionary<string, byte[]> Files { get; }

    public int Port { get; }

    public Uri Address { get; }

    /// <summary>The paths that were asked for, in order.</summary>
    public List<string> Requests { get; } = [];

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(() => ServeAsync(client));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // stopping
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                await using var stream = client.GetStream();
                var head = new StringBuilder();
                var buffer = new byte[4096];
                while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer, _stop.Token);
                    if (read == 0) return;
                    head.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }
                var target = Uri.UnescapeDataString(head.ToString().Split(' ')[1]);
                // The query ("?per_page=30") is not part of the file name
                var path = target.Contains('?', StringComparison.Ordinal) ? target[..target.IndexOf('?', StringComparison.Ordinal)] : target;
                lock (_gate) Requests.Add(path);
                var found = Files.TryGetValue(path.TrimStart('/'), out var body);
                body ??= Encoding.ASCII.GetBytes("not found");
                var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {(found ? "200 OK" : "404 Not Found")}\r\nContent-Length: {body.Length}\r\nContent-Type: application/octet-stream\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(header, _stop.Token);
                await stream.WriteAsync(body, _stop.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
            {
                // the client went away
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        try { _loop.Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException) { /* stopping */ }
        _stop.Dispose();
    }
}
