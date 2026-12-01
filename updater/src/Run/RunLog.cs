using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Run;

// Operator log. Every line goes to stdout ("docker compose logs updater") and, while a run is active, to
// /state/runs/<id>/run.log (the master) and a copy at /update/runs/<id>.log (for the app's "Details"
// dialog). Lines are German, one line each (line breaks removed), and every known secret is replaced
// before anything is written.
public sealed class RunLog(IFileSystem fs, IClock clock, UpdaterOptions options, TextWriter stdout)
{
    public const string Prefix = "[Klarix-Updater] ";
    public const string FileName = "run.log";
    private const int MaxCopyBytes = 256 * 1024;

    private readonly object _gate = new();
    private string? _runId;
    private readonly StringBuilder _runText = new();

    public string Scrub(string text)
    {
        foreach (var secret in options.Secrets)
            if (secret.Length > 0) text = text.Replace(secret, "***", StringComparison.Ordinal);
        return text;
    }

    public void Info(string line) => Write(line);
    public void Warn(string line) => Write("WARNUNG: " + line);
    public void Error(string line) => Write("FEHLER: " + line);

    // A multi-line block (technical detail, manual steps): each line on its own, all scrubbed.
    public void Block(string title, string text)
    {
        Write(title);
        foreach (var line in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
            if (line.Length > 0) Write("  " + line);
    }

    // /update is shared with the app, so whatever is at /update/runs is not trusted: a symbolic link there (a compromised
    // app can plant one) would carry the copies of the run logs, and the retention's deletions, into the folder it points
    // at (/backups, /state ...). A link is removed (never its target) and replaced by a real folder.
    public void EnsurePublicRunsDirectory()
    {
        var dir = options.PublicRunsDir;
        if (fs.IsSymlink(dir))
        {
            stdout.WriteLine(Prefix + "WARNUNG: " + dir + " war ein symbolischer Link und wird durch einen Ordner ersetzt.");
            stdout.Flush();
            fs.DeleteDirectory(dir);
        }
        fs.CreateDirectory(dir);
    }

    // True when the copies may be written: /update/runs is a real folder (it can be replaced by a link at any time).
    public bool PublicRunsDirectoryUsable() => !fs.IsSymlink(options.PublicRunsDir);

    public void BeginRun(string runId)
    {
        try { EnsurePublicRunsDirectory(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            stdout.WriteLine(Prefix + "WARNUNG: Ordner für die Protokollkopien nicht nutzbar: " + Text.Line(ex.Message));
        }
        lock (_gate)
        {
            _runId = runId;
            _runText.Clear();
            var existing = fs.ReadAllTextOrNull(RunLogPath(runId), 4 * 1024 * 1024);
            if (existing is not null) _runText.Append(existing);
        }
    }

    public void EndRun()
    {
        lock (_gate) { _runId = null; _runText.Clear(); }
    }

    public string RunLogPath(string runId) => Path.Combine(options.RunsDir, runId, FileName);
    public string PublicLogPath(string runId) => Path.Combine(options.PublicRunsDir, PublicLogName(runId));

    // The name of the copy in /update/runs; the status names it as error.logFile (the app reads it there).
    public static string PublicLogName(string runId) => runId + ".log";

    private void Write(string line)
    {
        var clean = Text.Line(Scrub(line));
        lock (_gate)
        {
            stdout.WriteLine(Prefix + clean);
            stdout.Flush();
            if (_runId is null) return;
            var stamped = clock.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) + " " + clean + "\n";
            _runText.Append(stamped);
            try
            {
                fs.AppendText(RunLogPath(_runId), stamped);
                // The copy for the app is rewritten whole and atomically, so the app never reads half a line. Never through
                // a link planted at /update/runs during the run (the app does not read through one either).
                if (PublicRunsDirectoryUsable())
                {
                    var text = _runText.Length <= MaxCopyBytes ? _runText.ToString() : _runText.ToString(_runText.Length - MaxCopyBytes, MaxCopyBytes);
                    fs.WriteAtomic(PublicLogPath(_runId), Encoding.UTF8.GetBytes(text));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                stdout.WriteLine(Prefix + "WARNUNG: Protokolldatei nicht schreibbar: " + Text.Line(ex.Message));
            }
        }
    }

    public IReadOnlyList<string> RunLines()
    {
        lock (_gate) return _runText.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
