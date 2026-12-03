using System.Diagnostics;
using System.IO.Pipes;
using System.Security;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// One running program per Windows user and data folder: a named mutex says "it runs", a named pipe takes the one command <c>show</c> - a
/// second start sends it and ends, the running program then brings its window to the front. Both names carry the Windows user's SID and the session id (named pipes
/// have no session namespace and are machine-wide, so a second account would otherwise meet the first one's pipe), differ in a development run so it can run next to an installed program, and differ for every data folder that
/// <c>KLARIX_DESKTOP_DATA_DIR</c> names (a test instance neither hands over to the installed program nor blocks it).
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string ShowCommand = "show";
    // The answer byte: the request will be acted on / it is dropped because the running copy is closing
    private const int Accepted = 'k';
    private const int Declined = 'n';
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _stop = new();
    private Thread? _listener;
    private int _disposed;

    private SingleInstance(Mutex mutex, string pipeName)
    {
        _mutex = mutex;
        _pipeName = pipeName;
    }

    /// <summary>
    /// The base of the mutex and pipe names: <c>Klarix.Desktop</c>, with <c>.Dev</c> in a development run and a hash of the folder when
    /// <paramref name="dataDirectory"/> names one (the same folder, compared without regard to case or a trailing separator, always gives the
    /// same id, another folder another one).
    /// </summary>
    internal static string Id(bool dev, string? dataDirectory = null)
    {
        var id = $"{Brand.ProductName}.Desktop{(dev ? ".Dev" : string.Empty)}";
        if (string.IsNullOrWhiteSpace(dataDirectory)) return id;
        var normalized = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant();
        return $"{id}.{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)), 0, 6)}";
    }

    /// <summary>
    /// The id plus the current user and session: the name every mutex and pipe of one running copy is built from. Pure, so the derivation is
    /// testable. A SID never contains a backslash, so the result is valid in both a mutex and a pipe name.
    /// </summary>
    internal static string Scoped(string id, string? userSid, int sessionId) =>
        $"{id}.{(string.IsNullOrWhiteSpace(userSid) ? "nouser" : userSid.Replace('\\', '_'))}.S{sessionId}";

    private static string CurrentScope(bool dev, string? dataDirectory)
    {
        string? sid = null;
        try { sid = WindowsIdentity.GetCurrent().User?.Value; }
        catch (Exception ex) when (ex is SecurityException or InvalidOperationException) { /* falls back to "nouser" */ }
        using var process = Process.GetCurrentProcess();
        return Scoped(Id(dev, dataDirectory), sid, process.SessionId);
    }

    /// <summary>
    /// Takes the instance; null when another copy of the program already runs (on the same data folder, when one is named). With
    /// <paramref name="wait"/> it waits that long for the running copy to let go of the instance (it is still closing).
    /// </summary>
    public static SingleInstance? TryAcquire(bool dev, string? dataDirectory = null, TimeSpan wait = default)
    {
        var id = CurrentScope(dev, dataDirectory);
        var mutex = new Mutex(initiallyOwned: false, $@"Local\{id}");
        try
        {
            if (!mutex.WaitOne(wait))
            {
                mutex.Dispose();
                return null;
            }
        }
        catch (AbandonedMutexException)
        {
            // The previous copy crashed: the mutex is ours now
        }
        return new SingleInstance(mutex, id + ".Pipe");
    }

    /// <summary>A second start: asks the running copy to show its window. False when none answers or the running copy is closing.</summary>
    public static bool SignalRunning(bool dev, string? dataDirectory = null)
    {
        // The second process is the one the user just started and may bring a window to the front; hand that right to the running copy
        Native.AllowSetForegroundWindow(-1);
        try
        {
            // CurrentUserOnly: only a pipe created by this same user
            using var pipe = new NamedPipeClientStream(".", CurrentScope(dev, dataDirectory) + ".Pipe", PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(5000);
            var bytes = Encoding.UTF8.GetBytes(ShowCommand + "\n");
            pipe.Write(bytes, 0, bytes.Length);
            pipe.Flush();
            return pipe.ReadByte() == Accepted;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Listens on a background thread; <paramref name="onShow"/> runs on that thread (marshal to the UI yourself) and says whether the
    /// request will be acted on (false while the program is closing: the second start is told and waits for the instance instead).
    /// </summary>
    public void Listen(Func<bool> onShow)
    {
        _listener = new Thread(() =>
        {
            string? lastFailure = null;
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    server.WaitForConnectionAsync(_stop.Token).GetAwaiter().GetResult();
                    lastFailure = null;
                    var buffer = new byte[32];
                    var read = server.Read(buffer, 0, buffer.Length);
                    var command = Encoding.UTF8.GetString(buffer, 0, read).Trim().ToLowerInvariant();
                    var accepted = command != ShowCommand || onShow();
                    server.WriteByte((byte)(accepted ? Accepted : Declined));
                    server.Flush();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    // A client that went away mid-command, or the pipe could not be created: never crash, never spin - wait briefly, listen
                    // again. A creation failure is logged once per distinct message, not every half second.
                    if (ex.Message != lastFailure)
                    {
                        lastFailure = ex.Message;
                        DesktopLog.Warn($"Befehlskanal für ein zweites Programmfenster: {ex.GetType().Name}: {ex.Message}");
                    }
                    if (_stop.Token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(500))) break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "Command pipe",
        };
        _listener.Start();
    }

    /// <summary>How a start ended up after meeting a running copy.</summary>
    internal enum HandoverOutcome
    {
        /// <summary>This process holds the instance and runs.</summary>
        Started,
        /// <summary>The running copy took the request and shows its window; this process ends.</summary>
        ShownRunning,
        /// <summary>The running copy neither took the request nor let go of the instance in time; this process ends.</summary>
        GaveUp,
    }

    /// <summary>How long a second start waits for a still-closing copy (its server stop plus a possible pre-update backup).</summary>
    internal static readonly TimeSpan HandoverWait = TimeSpan.FromSeconds(120);

    /// <summary>
    /// The start-up decision, with the three steps passed in so it can be tested with fakes: take the instance; else ask the running copy to
    /// show itself; if it does not (it answers "closing" or does not answer at all), wait a bounded time for it to let go and start normally.
    /// </summary>
    internal static (T? Instance, HandoverOutcome Outcome) Handover<T>(Func<T?> tryAcquire, Func<bool> signalRunning, Func<TimeSpan, T?> acquireWithin, TimeSpan wait)
        where T : class
    {
        if (tryAcquire() is { } first) return (first, HandoverOutcome.Started);
        if (signalRunning()) return (null, HandoverOutcome.ShownRunning);
        return acquireWithin(wait) is { } later ? (later, HandoverOutcome.Started) : (null, HandoverOutcome.GaveUp);
    }

    public void Dispose()
    {
        // Safe to call twice (an explicit release and a using block)
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _stop.Cancel();
        _listener?.Join(TimeSpan.FromSeconds(2));
        try { _mutex.ReleaseMutex(); }
        catch (ApplicationException) { /* not owned by this thread any more */ }
        _mutex.Dispose();
    }
}
