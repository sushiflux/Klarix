using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Klarix.Api;

public sealed class KlarixLogFormatter : ConsoleFormatter, IDisposable
{
    private readonly IDisposable? _optionsReload;
    private ConsoleFormatterOptions _options;

    // ANSI colours
    private const string Reset   = "\x1b[0m";
    private const string White   = "\x1b[97m";
    private const string Yellow  = "\x1b[93m";
    private const string Red     = "\x1b[91m";
    private const string Cyan    = "\x1b[96m";
    private const string Green   = "\x1b[92m";
    private const string Pink    = "\x1b[95m";
    private const string Gray    = "\x1b[90m";

    public KlarixLogFormatter(IOptionsMonitor<ConsoleFormatterOptions> options)
        : base("klarix")
    {
        _options = options.CurrentValue;
        _optionsReload = options.OnChange(o => _options = o);
    }

    public override void Write<TState>(
        in LogEntry<TState> entry,
        IExternalScopeProvider? scopeProvider,
        TextWriter writer)
    {
        var msg = entry.Formatter?.Invoke(entry.State, entry.Exception);
        if (msg is null) return;

        var category  = entry.Category ?? "";
        if (IsSuppressed(category, entry.EventId)) return;

        var level    = entry.LogLevel;
        var timestamp = _options.TimestampFormat is { } fmt
            ? DateTime.Now.ToString(fmt)
            : null;

        // ── Zeitstempel ──────────────────────────────────
        if (timestamp is not null)
            writer.Write($"{Gray}{timestamp}{Reset} ");

        // ── Log-Level Label ───────────────────────────────
        var (levelColor, levelLabel) = level switch
        {
            LogLevel.Trace       => (Gray,   "trce"),
            LogLevel.Debug       => (Gray,   "dbug"),
            LogLevel.Information => (Cyan,   "info"),
            LogLevel.Warning     => (Yellow, "warn"),
            LogLevel.Error       => (Red,    "fail"),
            LogLevel.Critical    => (Red,    "crit"),
            _                    => (Gray,   "    "),
        };
        writer.Write($"{levelColor}{levelLabel}:{Reset} ");

        // ── Kategorie + Farbe ─────────────────────────────
        var catColor = GetCategoryColor(category, msg);
        writer.Write($"{catColor}{ShortCategory(category)}{Reset}");
        writer.WriteLine();

        // ── Nachricht (immer weiß) ────────────────────────
        writer.Write($"      {White}{msg}{Reset}");

        // ── Exception ─────────────────────────────────────
        if (entry.Exception is { } ex)
            writer.Write($"\n      {Red}{ex}{Reset}");

        writer.WriteLine();
    }

    // DataProtection warns "No XML encryptor configured. Key {...} may be persisted to storage in
    // unencrypted form." Nothing here is protected with DataProtection and the key folder is
    // protected by file rights instead, so the warning is noise. Only this one event is dropped
    // (other warnings of the same category stay); the console logger skips a line when the
    // formatter writes nothing.
    private static bool IsSuppressed(string category, EventId eventId) =>
        eventId.Id == 35
        && category == "Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager";

    private static string GetCategoryColor(string category, string msg)
    {
        // Login / Auth
        if (category.Contains("Auth", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("login", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("token", StringComparison.OrdinalIgnoreCase)
            || category.Contains("Token", StringComparison.OrdinalIgnoreCase))
            return Pink;

        // System (Microsoft.*, System.*)
        if (category.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
            || category.StartsWith("System.", StringComparison.OrdinalIgnoreCase))
            return Cyan;

        // The app's own logs (Klarix.*)
        return Green;
    }

    private static string ShortCategory(string category)
    {
        // Letztes Segment: "Microsoft.EntityFrameworkCore.Database.Command" → "EFCore.Database.Command"
        if (category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase))
            return "EFCore" + category["Microsoft.EntityFrameworkCore".Length..];
        if (category.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase))
            return "AspNetCore" + category["Microsoft.AspNetCore".Length..];
        if (category.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
            return category["Microsoft.".Length..];
        return category;
    }

    public void Dispose() => _optionsReload?.Dispose();
}
