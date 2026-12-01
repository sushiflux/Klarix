using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Klarix.Updater.Infrastructure;

// One child process: a program and its arguments as a list (never a shell command line), and the
// COMPLETE environment of the child. The child inherits nothing from the updater's own environment, so
// the database password reaches only the PostgreSQL tools (as PGPASSWORD) and never docker, and nothing
// the operator set for the updater leaks into Compose's variable interpolation.
public sealed record ProcessSpec(
    string FileName,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Environment,
    TimeSpan Timeout,
    int MaxOutputChars = 256 * 1024);

public sealed record ProcessResult(int ExitCode, string Stdout, string Stderr, bool TimedOut)
{
    public bool Ok => ExitCode == 0 && !TimedOut;
}

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default);
}

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = spec.FileName,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        foreach (var arg in spec.Arguments) psi.ArgumentList.Add(arg);
        psi.Environment.Clear();
        foreach (var (key, value) in spec.Environment) psi.Environment[key] = value;

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start()) return new ProcessResult(-1, "", "process did not start", false);
        }
        catch (Win32Exception ex)
        {
            return new ProcessResult(-1, "", $"cannot start {Path.GetFileName(spec.FileName)}: {ex.Message}", false);
        }
        // No child ever reads from the updater.
        process.StandardInput.Close();

        var stdout = ReadCappedAsync(process.StandardOutput, spec.MaxOutputChars);
        var stderr = ReadCappedAsync(process.StandardError, 64 * 1024);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(spec.Timeout);
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Our own timeout and the caller's cancellation (a shutdown) both end here. Only the first is a
            // "timed out" result; a stop request must not be reported as a failure of the tool.
            timedOut = !cancellationToken.IsCancellationRequested;
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            if (!timedOut)
            {
                // Drain the readers so no pipe task is left behind, then report the cancellation.
                await stdout.ConfigureAwait(false);
                await stderr.ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
        var outText = await stdout.ConfigureAwait(false);
        var errText = await stderr.ConfigureAwait(false);
        return new ProcessResult(timedOut ? -1 : process.ExitCode, outText, errText, timedOut);
    }

    // Keeps at most `max` characters and drains the rest, so a chatty child can neither fill the
    // updater's memory nor block on a full pipe.
    private static async Task<string> ReadCappedAsync(StreamReader reader, int max)
    {
        var sb = new StringBuilder();
        var buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            var room = max - sb.Length;
            if (room > 0) sb.Append(buffer, 0, Math.Min(room, read));
        }
        return sb.ToString();
    }
}
