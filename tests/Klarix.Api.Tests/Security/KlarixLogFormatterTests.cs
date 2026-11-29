using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Klarix.Api.Tests.Security;

// The console formatter drops exactly one harmless DataProtection warning and nothing else.
public sealed class KlarixLogFormatterTests
{
    private const string KeyManager = "Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager";

    private sealed class FixedOptions(ConsoleFormatterOptions value) : IOptionsMonitor<ConsoleFormatterOptions>
    {
        public ConsoleFormatterOptions CurrentValue => value;
        public ConsoleFormatterOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<ConsoleFormatterOptions, string?> listener) => null;
    }

    private static string Render(string category, int eventId, LogLevel level, string message)
    {
        using var formatter = new KlarixLogFormatter(new FixedOptions(new ConsoleFormatterOptions()));
        var entry = new LogEntry<string>(level, category, new EventId(eventId), message, null, (s, _) => s);
        var writer = new StringWriter();
        formatter.Write(entry, null, writer);
        return writer.ToString();
    }

    [Fact]
    public void The_no_XML_encryptor_warning_produces_no_output()
    {
        var text = Render(KeyManager, 35, LogLevel.Warning,
            "No XML encryptor configured. Key {abc} may be persisted to storage in unencrypted form.");
        Assert.Equal("", text);
    }

    [Fact]
    public void Other_warnings_of_the_same_category_are_still_written()
    {
        var text = Render(KeyManager, 59, LogLevel.Warning, "Using an in-memory repository.");
        Assert.Contains("Using an in-memory repository.", text);
    }

    [Fact]
    public void Event_35_of_another_category_is_still_written()
    {
        var text = Render("Klarix.Api.Something", 35, LogLevel.Warning, "keep me");
        Assert.Contains("keep me", text);
    }
}
