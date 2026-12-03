using Microsoft.Extensions.Logging;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// The program's own log: start, stop and every error the window shows, in the same file and the same line shape as the server's
/// logger (<see cref="LogLine"/>). German, like the operator lines of the rest of Klarix.
/// </summary>
internal static class DesktopLog
{
    private const string Category = "Klarix.Desktop";
    private static DailyLogFile? _file;

    public static DailyLogFile? Sink => _file;

    /// <summary>The path of today's file, for dialogs that name it; null before <see cref="Init"/> or when the folder is unusable.</summary>
    public static string? File => _file?.CurrentPath;

    public static void Init(string logDirectory) => _file = new DailyLogFile(logDirectory);

    public static void Info(string message) => Write(LogLevel.Information, message);

    public static void Warn(string message) => Write(LogLevel.Warning, message);

    public static void Error(string message) => Write(LogLevel.Error, message);

    private static void Write(LogLevel level, string message) =>
        _file?.Write(LogLine.Format(DateTime.Now, level, Category, message, null));
}

/// <summary>The line shape of the server's console formatter (timestamp and level, category, indented message), without colours.</summary>
internal static class LogLine
{
    public static string Format(DateTime at, LogLevel level, string category, string message, Exception? exception)
    {
        var label = level switch
        {
            LogLevel.Trace => "trce",
            LogLevel.Debug => "dbug",
            LogLevel.Information => "info",
            LogLevel.Warning => "warn",
            LogLevel.Error => "fail",
            LogLevel.Critical => "crit",
            _ => "    ",
        };
        var text = $"{at.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)} {label}: {category}{Environment.NewLine}      {message}";
        if (exception is not null) text += $"{Environment.NewLine}      {exception}";
        return text + Environment.NewLine;
    }
}

/// <summary>Hands the server's logging to <see cref="DailyLogFile"/> (a WinExe has no console).</summary>
internal sealed class FileLoggerProvider(DailyLogFile file) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(file, categoryName);

    public void Dispose()
    {
    }

    private sealed class FileLogger(DailyLogFile file, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            file.Write(LogLine.Format(DateTime.Now, logLevel, category, formatter(state, exception), exception));
        }
    }
}
