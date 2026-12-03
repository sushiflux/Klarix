using Klarix.Desktop.Ui;

namespace Klarix.Desktop.Tests;

/// <summary>Contract 3.3: what the host accepts from the page, in the order of the checks.</summary>
public sealed class ShellMessagesTests
{
    private static readonly Uri Origin = new("http://127.0.0.1:5000/");
    private const string Source = "http://127.0.0.1:5000/accounts";

    private static ShellMessage? Parse(string json, string source = Source) => ShellMessages.Parse(source, json, Origin, out _);

    private static string Reason(string json, string source = Source)
    {
        ShellMessages.Parse(source, json, Origin, out var reason);
        return reason ?? "accepted";
    }

    [Theory]
    [InlineData("""{"v":1,"type":"shell.ready"}""", ShellKind.Ready)]
    [InlineData("""{"v":1,"type":"window.minimize"}""", ShellKind.Minimize)]
    [InlineData("""{"v":1,"type":"window.toggleMaximize"}""", ShellKind.ToggleMaximize)]
    [InlineData("""{"v":1,"type":"window.close"}""", ShellKind.Close)]
    public void The_simple_messages_are_accepted(string json, ShellKind kind) => Assert.Equal(kind, Parse(json)?.Kind);

    [Fact]
    public void Appearance_carries_theme_language_and_two_colours()
    {
        var message = Parse("""{"v":1,"type":"shell.appearance","theme":"dark","language":"en","topbar":"#1A1A1A","border":"#2e2e2e"}""");
        Assert.Equal(new ShellMessage(ShellKind.Appearance, "dark", "en", "#1A1A1A", "#2e2e2e"), message);
    }

    [Theory]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"blue","language":"en","topbar":"#1A1A1A","border":"#2e2e2e"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"dark","language":"fr","topbar":"#1A1A1A","border":"#2e2e2e"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"dark","language":"en","topbar":"#1A1A1","border":"#2e2e2e"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"dark","language":"en","topbar":"1A1A1A","border":"#2e2e2e"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"dark","language":"en","topbar":"#1A1A1A","border":"red"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"dark","language":"en","topbar":"#1A1A1A\n","border":"#2e2e2e"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"dark","language":"en","topbar":"#1A1A1A"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":"Dark","language":"en","topbar":"#1A1A1A","border":"#2e2e2e"}""")]
    [InlineData("""{"v":1,"type":"shell.appearance","theme":1,"language":"en","topbar":"#1A1A1A","border":"#2e2e2e"}""")]
    public void Appearance_with_a_bad_value_is_dropped(string json) => Assert.Equal("ungültige Darstellung", Reason(json));

    [Theory]
    [InlineData("http://127.0.0.1:5001/", "fremde Herkunft")]
    [InlineData("https://127.0.0.1:5000/", "fremde Herkunft")]
    [InlineData("http://localhost:5000/", "fremde Herkunft")]
    [InlineData("https://example.com/", "fremde Herkunft")]
    [InlineData("about:blank", "fremde Herkunft")]
    [InlineData("", "fremde Herkunft")]
    public void A_foreign_sender_is_dropped_first(string source, string reason) => Assert.Equal(reason, Reason("""{"v":1,"type":"shell.ready"}""", source));

    [Fact]
    public void A_message_over_2_kb_is_dropped()
    {
        var padding = new string('x', ShellMessages.MaxLength);
        Assert.Equal("zu groß", Reason($$"""{"v":1,"type":"shell.ready","padding":"{{padding}}"}"""));
        // At the limit it still passes
        var fits = """{"v":1,"type":"shell.ready","p":""" + "\"" + new string('x', ShellMessages.MaxLength - 40) + "\"}";
        Assert.True(fits.Length <= ShellMessages.MaxLength);
        Assert.Equal(ShellKind.Ready, Parse(fits)?.Kind);
    }

    [Theory]
    [InlineData("[1,2]", "kein Objekt")]
    [InlineData("\"shell.ready\"", "kein Objekt")]
    [InlineData("null", "kein Objekt")]
    [InlineData("42", "kein Objekt")]
    [InlineData("{not json", "kein JSON")]
    [InlineData("", "kein JSON")]
    [InlineData("""{"type":"shell.ready"}""", "falsche Version")]
    [InlineData("""{"v":2,"type":"shell.ready"}""", "falsche Version")]
    [InlineData("""{"v":"1","type":"shell.ready"}""", "falsche Version")]
    [InlineData("""{"v":1.5,"type":"shell.ready"}""", "falsche Version")]
    [InlineData("""{"v":1}""", "kein Typ")]
    [InlineData("""{"v":1,"type":7}""", "kein Typ")]
    [InlineData("""{"v":1,"type":"window.destroy"}""", "unbekannter Typ")]
    [InlineData("""{"v":1,"type":"Shell.Ready"}""", "unbekannter Typ")]
    [InlineData("""{"v":1,"type":"window.state","maximized":true,"active":true}""", "unbekannter Typ")]
    public void A_bad_shape_is_dropped_with_its_reason(string json, string reason) => Assert.Equal(reason, Reason(json));

    [Fact]
    public void The_message_to_the_page_is_exactly_the_documented_shape()
    {
        Assert.Equal("""{"v":1,"type":"window.state","maximized":true,"active":false}""", ShellMessages.WindowState(maximized: true, active: false));
        Assert.Equal("""{"v":1,"type":"window.state","maximized":false,"active":true}""", ShellMessages.WindowState(maximized: false, active: true));
    }
}
