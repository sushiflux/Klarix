using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// One running program per Windows user, session and data folder: a named mutex says "it runs", a named pipe takes the one command <c>show</c> - a
/// second start sends it and ends, the running program then brings its window to the front.
/// <para>
/// Any process can create an object under a name it knows. The mutex needs a fixed name, so one that somebody else created is recognised (wrong
/// owner, rights or integrity) and never waited for. The pipe has a new random name at every start; the running copy writes it into a file in the data
/// folder, and a second start talks to it only after checking that the process behind the pipe is the one that wrote the file. The mutex is a
/// convenience: what keeps two programs off the same database is the server's lock file in the data folder, which reports the second one with a visible
/// error. So when nobody trustworthy answers, the program starts instead of giving up.
/// </para>
/// <para>
/// The mutex name carries the Windows user's SID and the session id, differs in a development run so it can run next to an installed program, and differs for
/// every data folder that <c>KLARIX_DESKTOP_DATA_DIR</c> names (a test instance neither hands over to the installed program nor blocks it).
/// </para>
/// </summary>
internal sealed partial class SingleInstance : IDisposable
{
    public const string UnguardedLog =
        "Die Windows-Sperre für den einmaligen Programmstart ist belegt, aber es antwortet kein laufendes Klarix. Das Programm startet trotzdem; nutzt doch ein anderes Klarix den Datenordner, meldet das der Server.";

    private const string ShowCommand = "show";
    // The answer byte: the request will be acted on / it is dropped because the running copy is closing
    private const int Accepted = 'k';
    private const int Declined = 'n';
    // How long either side waits for the other one's next byte
    private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(3);
    // How often the running copy looks after its address file: more often than a second start gives up looking for it (SignalTime)
    private static readonly TimeSpan RepublishTime = TimeSpan.FromSeconds(3);
    private readonly Mutex? _mutex;
    private readonly CancellationTokenSource _stop = new();
    private Thread? _listener;
    private int _disposed;

    private SingleInstance(Mutex? mutex) => _mutex = mutex;

    /// <summary>What the running copy tells a second start: the name of its pipe and its process.</summary>
    internal sealed record Address(string Pipe, int ProcessId);

    [GeneratedRegex(@"^[A-Za-z]+\.Desktop\.[0-9A-F]{32}\z")]
    private static partial Regex PipeName();

    /// <summary>
    /// The base of the mutex name: <c>Klarix.Desktop</c>, with <c>.Dev</c> in a development run and a hash of the folder when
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
    /// The id plus the current user and session: the name of the mutex. Pure, so the derivation is
    /// testable. A SID never contains a backslash, so the result is valid in a mutex name.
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
    /// Takes the instance; null when another copy of the program already runs (on the same data folder, when one is named) or a stranger holds
    /// the name. With <paramref name="wait"/> it waits that long for the running copy to let go of the instance (it is still closing); a
    /// stranger's object is not waited for.
    /// </summary>
    public static SingleInstance? TryAcquire(bool dev, string? dataDirectory = null, TimeSpan wait = default)
    {
        Mutex mutex;
        try
        {
            // CurrentUserOnly refuses an existing object that is not owned by this user, is open to others or was made by a low-integrity process
            mutex = new Mutex(initiallyOwned: false, CurrentScope(dev, dataDirectory), new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true });
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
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
        return new SingleInstance(mutex);
    }

    /// <summary>An instance without the mutex, for <see cref="HandoverOutcome.StartUnguarded"/>: it still listens, so later starts find it.</summary>
    public static SingleInstance Unguarded() => new(mutex: null);

    internal enum SignalResult
    {
        /// <summary>The running copy shows its window.</summary>
        Shown,
        /// <summary>The running copy is closing.</summary>
        Closing,
        /// <summary>No running copy could be found, or what answered is not provably one.</summary>
        NobodyThere,
    }

    /// <summary>How long a second start looks for the running copy, which may itself be just starting.</summary>
    internal static readonly TimeSpan SignalTime = TimeSpan.FromSeconds(5);

    /// <summary>A second start: asks the running copy, found through <paramref name="instanceFile"/>, to show its window.</summary>
    public static SignalResult SignalRunning(string instanceFile, TimeSpan? time = null)
    {
        var clock = Stopwatch.StartNew();
        do
        {
            // Read again each time: a file left by a crashed copy is replaced as soon as the new one listens
            if (ReadAddress(instanceFile) is { } address && Ask(address) is { } answer) return answer;
            Thread.Sleep(100);
        }
        while (clock.Elapsed < (time ?? SignalTime));
        return SignalResult.NobodyThere;
    }

    /// <summary>One attempt; null when nobody answers there or it is not the program that wrote the file.</summary>
    private static SignalResult? Ask(Address address)
    {
        try
        {
            // CurrentUserOnly: only a pipe owned by this same user. Anonymous: whoever is at the other end cannot act in this user's name.
            using var pipe = new NamedPipeClientStream(".", address.Pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            pipe.Connect(500);
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != address.ProcessId || !IsThisProgram(server)) return null;

            // This process is the one the user just started and may bring a window to the front; hand that right to the running copy, and only to it
            Native.AllowSetForegroundWindow(server);
            using var timeout = new CancellationTokenSource(AnswerTime);
            pipe.WriteAsync(Encoding.UTF8.GetBytes(ShowCommand + "\n"), timeout.Token).AsTask().GetAwaiter().GetResult();
            var answer = new byte[1];
            if (pipe.ReadAsync(answer, timeout.Token).AsTask().GetAwaiter().GetResult() == 0) return null;
            return answer[0] == Accepted ? SignalResult.Shown : SignalResult.Closing;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException)
        {
            return null;
        }
    }

    // The file name, not the whole path: a copy started from another folder on the same data hands over too
    private static bool IsThisProgram(int processId)
    {
        try
        {
            using var other = Process.GetProcessById(processId);
            using var self = Process.GetCurrentProcess();
            return string.Equals(other.ProcessName, self.ProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    internal static Address? ReadAddress(string instanceFile)
    {
        try
        {
            if (!File.Exists(instanceFile)) return null;
            return JsonSerializer.Deserialize<Address>(File.ReadAllText(instanceFile)) is { Pipe: not null } address && PipeName().IsMatch(address.Pipe) ? address : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Listens on a background thread and names the pipe in <paramref name="instanceFile"/>; <paramref name="onShow"/> runs on that thread
    /// (marshal to the UI yourself) and says whether the request will be acted on (false while the program is closing: the second start is
    /// told and waits for the instance instead).
    /// </summary>
    public void Listen(string instanceFile, Func<bool> onShow)
    {
        _listener = new Thread(() =>
        {
            string? lastFailure = null;
            var pause = TimeSpan.FromMilliseconds(500);
            while (!_stop.IsCancellationRequested)
            {
                var name = $"{Brand.ProductName}.Desktop.{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
                try
                {
                    using var server = CreatePipe(name);
                    var address = JsonSerializer.Serialize(new Address(name, Environment.ProcessId));
                    PrivateFile.WriteAtomic(instanceFile, address, ownerOnly: true);
                    // One pipe for the whole run: its name is never free for somebody else between two requests
                    while (true)
                    {
                        var connection = server.WaitForConnectionAsync(_stop.Token);
                        while (Task.WaitAny([connection], RepublishTime) < 0) Republish(instanceFile, name, address);
                        connection.GetAwaiter().GetResult();
                        Answer(server, onShow);
                        server.Disconnect();
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
                {
                    // The pipe or its file could not be created, or the pipe broke: never crash, never spin - wait, longer each time, and try again under a
                    // new name. Logged once per kind of failure, not at every attempt.
                    var failure = $"{ex.GetType().Name} {ex.HResult:X8}";
                    if (failure != lastFailure)
                    {
                        lastFailure = failure;
                        DesktopLog.Warn($"Befehlskanal für ein zweites Programmfenster: {ex.GetType().Name}: {ex.Message}");
                    }
                    if (_stop.Token.WaitHandle.WaitOne(pause)) break;
                    pause = TimeSpan.FromSeconds(Math.Min(pause.TotalSeconds * 2, 60));
                }
                finally
                {
                    // Only our own entry: another copy may have written its own since
                    if (ReadAddress(instanceFile)?.Pipe == name) TryDelete(instanceFile);
                }
            }
        })
        {
            IsBackground = true,
            Name = "Command pipe",
        };
        _listener.Start();
    }

    /// <summary>
    /// Puts this copy's address back when the file no longer leads to a running copy: a second copy that started without the instance wrote its
    /// own there and took it along when it ended. Without this every later start would find nobody although this copy runs.
    /// </summary>
    private static void Republish(string instanceFile, string pipe, string address)
    {
        if (ReadAddress(instanceFile) is { } current && (current.Pipe == pipe || IsThisProgram(current.ProcessId))) return;
        try
        {
            if (Directory.Exists(Path.GetDirectoryName(instanceFile))) PrivateFile.WriteAtomic(instanceFile, address, ownerOnly: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* tried again a moment later */ }
    }

    private static NamedPipeServerStream CreatePipe(string name)
    {
        // This user only, and not over the network. The label keeps low-integrity processes of the same user from occupying the one connection;
        // setting it needs the right to change the owner on the handle.
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        var server = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            inBufferSize: 0, outBufferSize: 0, security, HandleInheritability.None, PipeAccessRights.TakeOwnership);
        try
        {
            IntegrityLabel.Set(server.SafePipeHandle);
            return server;
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    /// <summary>One request. A client that says nothing, does not read or goes away mid-command costs a few seconds at most, never the channel.</summary>
    private void Answer(NamedPipeServerStream server, Func<bool> onShow)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(AnswerTime);
        try
        {
            var buffer = new byte[32];
            var read = server.ReadAsync(buffer, timeout.Token).AsTask().GetAwaiter().GetResult();
            if (read == 0) return;
            var command = Encoding.UTF8.GetString(buffer, 0, read).Trim().ToLowerInvariant();
            var accepted = command == ShowCommand && onShow();
            server.WriteAsync(new[] { (byte)(accepted ? Accepted : Declined) }, timeout.Token).AsTask().GetAwaiter().GetResult();
            // Wait until the client has closed its end: disconnecting earlier could discard the answer
            _ = server.ReadAsync(buffer, timeout.Token).AsTask().GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException || (ex is OperationCanceledException && !_stop.IsCancellationRequested))
        {
            // The next request gets its turn
        }
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a stale file only names a pipe that is gone */ }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafeHandle pipe, out int processId);

    /// <summary>How a start ended up after meeting a running copy.</summary>
    internal enum HandoverOutcome
    {
        /// <summary>This process holds the instance and runs.</summary>
        Started,
        /// <summary>The running copy took the request and shows its window; this process ends.</summary>
        ShownRunning,
        /// <summary>The running copy is closing but did not let go of the instance in time; this process ends.</summary>
        GaveUp,
        /// <summary>
        /// The instance is taken, but no running copy of the program could be found: a stranger holds the name, or a copy hangs. This process
        /// starts without it; if a copy does use the data folder, the server refuses to start and the window says so.
        /// </summary>
        StartUnguarded,
    }

    /// <summary>How long a second start waits for a still-closing copy (its server stop plus a possible pre-update backup).</summary>
    internal static readonly TimeSpan HandoverWait = TimeSpan.FromSeconds(120);

    /// <summary>How long a second start still waits for the instance when nobody answered.</summary>
    internal static readonly TimeSpan UnansweredWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The start-up decision, with the three steps passed in so it can be tested with fakes: take the instance; else ask the running copy to
    /// show itself; if it is closing or does not answer, wait a bounded time for it to let go and start normally. The instance is null for
    /// every outcome but <see cref="HandoverOutcome.Started"/>.
    /// </summary>
    internal static (T? Instance, HandoverOutcome Outcome) Handover<T>(Func<T?> tryAcquire, Func<SignalResult> signalRunning, Func<TimeSpan, T?> acquireWithin)
        where T : class
    {
        if (tryAcquire() is { } first) return (first, HandoverOutcome.Started);
        var signal = signalRunning();
        if (signal == SignalResult.Shown) return (null, HandoverOutcome.ShownRunning);
        if (acquireWithin(signal == SignalResult.Closing ? HandoverWait : UnansweredWait) is { } later) return (later, HandoverOutcome.Started);
        return (null, signal == SignalResult.Closing ? HandoverOutcome.GaveUp : HandoverOutcome.StartUnguarded);
    }

    public void Dispose()
    {
        // Safe to call twice (an explicit release and a using block)
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _stop.Cancel();
        _listener?.Join(TimeSpan.FromSeconds(2));
        if (_mutex is null) return;
        try { _mutex.ReleaseMutex(); }
        catch (ApplicationException) { /* not owned by this thread any more */ }
        _mutex.Dispose();
    }
}
