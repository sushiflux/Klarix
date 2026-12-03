using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// The stable address of the program: the port of the embedded server is remembered per data folder (<c>port.json</c>), so the web origin
/// <c>http://127.0.0.1:&lt;port&gt;</c> is the same at every start. Everything the UI keeps in browser storage (theme, language, design, sidebar,
/// seen hints, local copies of unsaved input) belongs to the origin and would be lost with a random port at every start. The port is no secret
/// and gives no access: the exact Host check and the per-run cookie still guard every API request. A data folder of its own
/// (<c>KLARIX_DESKTOP_DATA_DIR</c>, a test copy) has its own file and so its own port.
/// </summary>
internal static class DesktopPort
{
    internal const string FileName = "port.json";

    /// <summary>The choice for a start: the port to bind first and the one that was stored before (null when there was none or it was unusable).</summary>
    internal sealed record Choice(int Port, int? Stored);

    private sealed record Stored(int Port);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal static string FilePath(string dataDirectory) => Path.Combine(dataDirectory, FileName);

    /// <summary>The stored port, or null when the file is missing, damaged or holds a port that makes no sense (below 1024, above 65535).</summary>
    internal static int? Read(string dataDirectory)
    {
        try
        {
            var file = FilePath(dataDirectory);
            if (!File.Exists(file)) return null;
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(file), Json);
            return stored is { Port: >= 1024 and <= 65535 } ? stored.Port : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            DesktopLog.Warn($"{FileName} nicht lesbar ({ex.Message}) - es wird ein neuer Port gewählt.");
            return null;
        }
    }

    /// <summary>
    /// The stored port when it is free right now, otherwise a new free one. <paramref name="isFree"/> and <paramref name="freePort"/> are the
    /// operating system's answers (replaceable in tests).
    /// </summary>
    internal static Choice Choose(string dataDirectory, Func<int, bool>? isFree = null, Func<int>? freePort = null)
    {
        isFree ??= IsFree;
        freePort ??= FreeLoopbackPort;
        var stored = Read(dataDirectory);
        return stored is { } port && isFree(port) ? new Choice(port, stored) : new Choice(freePort(), stored);
    }

    /// <summary>
    /// Stores the port that really bound, when it differs from the stored one. Returns the German log line and whether it is a warning (a
    /// stored port that was taken, so the browser storage of the old address is out of reach), null when nothing changed. A file that cannot
    /// be written is no reason to fail: the program runs on this port, only the next start picks another one.
    /// </summary>
    internal static (string Line, bool Warning)? Remember(string dataDirectory, int port, int? stored)
    {
        if (stored == port) return null;
        try
        {
            PrivateFile.WriteAtomic(FilePath(dataDirectory), JsonSerializer.Serialize(new Stored(port), Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return ($"Der Port {port} konnte nicht in {FileName} gespeichert werden ({ex.Message}); beim nächsten Start ändert sich die Adresse und der Browser-Speicher geht verloren.", true);
        }
        return stored is { } old
            ? ($"Der gespeicherte Port {old} war belegt; neuer Port {port} gespeichert. Der Browser-Speicher der bisherigen Adresse (Design, Sprache, Seitenleiste, gesehene Hinweise, lokale Kopien ungespeicherter Eingaben) ist unter der neuen Adresse nicht erreichbar.", true)
            : ($"Port {port} für die Adresse dieses Datenordners gespeichert ({FileName}); er bleibt bei jedem Start gleich.", false);
    }

    /// <summary>True when 127.0.0.1:<paramref name="port"/> can be bound right now.</summary>
    internal static bool IsFree(int port)
    {
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>A free port on 127.0.0.1 (the OS hands out an unused one from its dynamic range).</summary>
    internal static int FreeLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}
