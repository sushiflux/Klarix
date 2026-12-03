using System.Globalization;
using System.Text;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// <c>logs\klarix-YYYY-MM-DD.log</c> in the data folder (contract 2.1): one file per day, at most 10 MB of it (then one closing line and
/// nothing more that day), files older than 14 days are deleted at the first write of a day. Used by the host's own log and by the
/// server's logger, so there is one file to read. A write that fails never disturbs the program.
/// </summary>
internal sealed class DailyLogFile(string directory, Func<DateTime>? clock = null)
{
    public const long MaxBytesPerDay = 10L * 1024 * 1024;
    public const int KeepDays = 14;

    private readonly Lock _gate = new();
    private readonly Func<DateTime> _now = clock ?? (() => DateTime.Now);
    private DateTime _purgedOn = DateTime.MinValue;
    private bool _limitReported;

    public string Directory => directory;

    public static string FileNameFor(DateTime day) => $"klarix-{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.log";

    public string CurrentPath => Path.Combine(directory, FileNameFor(_now()));

    public void Write(string text)
    {
        try
        {
            lock (_gate)
            {
                var now = _now();
                System.IO.Directory.CreateDirectory(directory);
                if (_purgedOn.Date != now.Date)
                {
                    Purge(now);
                    _purgedOn = now;
                    _limitReported = false;
                }
                var path = Path.Combine(directory, FileNameFor(now));
                var length = File.Exists(path) ? new FileInfo(path).Length : 0;
                if (length >= MaxBytesPerDay)
                {
                    if (!_limitReported)
                    {
                        _limitReported = true;
                        File.AppendAllText(path, $"{Environment.NewLine}[Klarix] Tagesgrenze von 10 MB erreicht, weitere Zeilen dieses Tages werden nicht geschrieben.{Environment.NewLine}", Encoding.UTF8);
                    }
                    return;
                }
                File.AppendAllText(path, text, Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never take the program down
        }
    }

    /// <summary>Deletes the log files of days before the last <see cref="KeepDays"/> days (only files named like our own).</summary>
    internal void Purge(DateTime now)
    {
        var oldest = now.Date.AddDays(-(KeepDays - 1));
        foreach (var file in System.IO.Directory.EnumerateFiles(directory, "klarix-*.log"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length != "klarix-yyyy-MM-dd".Length) continue;
            if (!DateTime.TryParseExact(name["klarix-".Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
            if (day < oldest)
            {
                try { File.Delete(file); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* still open elsewhere: next day */ }
            }
        }
    }
}
