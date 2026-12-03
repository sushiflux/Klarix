using Klarix.Desktop.Hosting;
using Microsoft.Extensions.Logging;

namespace Klarix.Desktop.Tests;

public sealed class LoggingTests
{
    [Fact]
    public void A_line_has_the_shape_of_the_servers_console_formatter()
    {
        var at = new DateTime(2026, 12, 3, 14, 5, 9, 7);
        var nl = Environment.NewLine;
        Assert.Equal($"2026-12-03 14:05:09.007 warn: Klarix.Test{nl}      hello{nl}", LogLine.Format(at, LogLevel.Warning, "Klarix.Test", "hello", null));
        var withException = LogLine.Format(at, LogLevel.Error, "c", "m", new InvalidOperationException("boom"));
        Assert.Contains("fail: c", withException);
        Assert.Contains("InvalidOperationException: boom", withException);
    }

    [Fact]
    public void The_file_is_named_by_day()
    {
        Assert.Equal("klarix-2026-12-03.log", DailyLogFile.FileNameFor(new DateTime(2026, 12, 3, 23, 59, 0)));
    }

    [Fact]
    public void Writing_appends_to_the_file_of_the_day_and_creates_the_folder()
    {
        using var temp = new TempFolder();
        var now = new DateTime(2026, 12, 3, 10, 0, 0);
        var log = new DailyLogFile(Path.Combine(temp.Path, "logs"), () => now);
        log.Write("one\n");
        log.Write("two\n");
        Assert.Equal("one\ntwo\n", File.ReadAllText(log.CurrentPath));
        now = now.AddDays(1);
        log.Write("next\n");
        Assert.Equal("next\n", File.ReadAllText(log.CurrentPath));
        Assert.Equal(2, Directory.GetFiles(log.Directory).Length);
    }

    [Fact]
    public void Files_older_than_14_days_are_deleted_and_foreign_files_stay()
    {
        using var temp = new TempFolder();
        var now = new DateTime(2026, 12, 20, 8, 0, 0);
        foreach (var name in new[] { "klarix-2026-12-06.log", "klarix-2026-12-07.log", "klarix-2026-11-01.log", "klarix-2026-12-19.log", "notes.txt", "klarix-xxxx-xx-xx.log", "klarix-2026-12-01.log.bak" })
        {
            File.WriteAllText(temp.File(name), "x");
        }
        new DailyLogFile(temp.Path, () => now).Write("today\n");
        var left = Directory.GetFiles(temp.Path).Select(Path.GetFileName).Order().ToArray();
        // Kept: the 14 days from 2026-12-07 on; gone: 12-06 and 11-01
        Assert.Equal(new[] { "klarix-2026-12-07.log", "klarix-2026-12-19.log", "klarix-2026-12-20.log", "klarix-2026-12-01.log.bak", "klarix-xxxx-xx-xx.log", "notes.txt" }.Order().ToArray(), left);
    }

    [Fact]
    public void A_day_is_capped_at_10_mb_with_one_note()
    {
        using var temp = new TempFolder();
        var log = new DailyLogFile(temp.Path, () => new DateTime(2026, 12, 3, 10, 0, 0));
        Directory.CreateDirectory(temp.Path);
        using (var stream = File.Create(log.CurrentPath))
        {
            stream.SetLength(DailyLogFile.MaxBytesPerDay);
        }
        log.Write("over the limit\n");
        log.Write("and again\n");
        var text = File.ReadAllText(log.CurrentPath).Replace("\0", string.Empty);
        Assert.DoesNotContain("over the limit", text);
        Assert.DoesNotContain("and again", text);
        Assert.Single(text.Split("Tagesgrenze", StringSplitOptions.None).Skip(1));
        Assert.True(new FileInfo(log.CurrentPath).Length < DailyLogFile.MaxBytesPerDay + 4096);
    }

    [Fact]
    public void A_file_that_cannot_be_written_never_throws()
    {
        using var temp = new TempFolder();
        // A folder named like the day's file
        var now = new DateTime(2026, 12, 3);
        Directory.CreateDirectory(temp.File(DailyLogFile.FileNameFor(now)));
        new DailyLogFile(temp.Path, () => now).Write("x");
    }

    [Fact]
    public void The_logger_provider_writes_every_level_but_none()
    {
        using var temp = new TempFolder();
        var now = new DateTime(2026, 12, 3, 10, 0, 0);
        var file = new DailyLogFile(temp.Path, () => now);
        using var provider = new FileLoggerProvider(file);
        var logger = provider.CreateLogger("Cat");
        Assert.False(logger.IsEnabled(LogLevel.None));
        Assert.True(logger.IsEnabled(LogLevel.Debug));
        logger.LogInformation("from the server {Value}", 42);
        logger.LogError(new IOException("disk"), "failed");
        var text = File.ReadAllText(file.CurrentPath);
        Assert.Contains("info: Cat", text);
        Assert.Contains("from the server 42", text);
        Assert.Contains("fail: Cat", text);
        Assert.Contains("IOException: disk", text);
    }
}
