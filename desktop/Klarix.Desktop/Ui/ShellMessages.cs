using System.Text.Json;
using System.Text.RegularExpressions;

namespace Klarix.Desktop.Ui;

public enum ShellKind
{
    Ready,
    Minimize,
    ToggleMaximize,
    Close,
    Appearance,
}

/// <summary>A page message that passed the checks. <see cref="Theme"/>, <see cref="Language"/>, <see cref="TopBar"/> and <see cref="Border"/> are set for <see cref="ShellKind.Appearance"/> only.</summary>
internal sealed record ShellMessage(ShellKind Kind, string? Theme = null, string? Language = null, string? TopBar = null, string? Border = null);

/// <summary>
/// The page-to-host messages of contract 3.3, checked in this order: the sender is the own origin (scheme, host and port), at most 2 KB, a
/// JSON object, <c>v == 1</c>, a known <c>type</c>, colours exactly <c>#RRGGBB</c>, enums exact. Anything else is dropped (the caller logs it
/// once). Also builds the one message the host sends back.
/// </summary>
internal static partial class ShellMessages
{
    public const int MaxLength = 2048;

    public static ShellMessage? Parse(string? source, string? json, Uri ownOrigin, out string? reject)
    {
        reject = null;
        if (!Uri.TryCreate(source, UriKind.Absolute, out var s) || !NavigationPolicy.SameOrigin(s, ownOrigin))
        {
            reject = "fremde Herkunft";
            return null;
        }
        if (json is null || json.Length > MaxLength)
        {
            reject = "zu groß";
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { reject = "kein Objekt"; return null; }
            if (!root.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version != 1)
            {
                reject = "falsche Version";
                return null;
            }
            if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) { reject = "kein Typ"; return null; }
            switch (type.GetString())
            {
                case "shell.ready": return new ShellMessage(ShellKind.Ready);
                case "window.minimize": return new ShellMessage(ShellKind.Minimize);
                case "window.toggleMaximize": return new ShellMessage(ShellKind.ToggleMaximize);
                case "window.close": return new ShellMessage(ShellKind.Close);
                case "shell.appearance":
                    var theme = Text(root, "theme");
                    var language = Text(root, "language");
                    var topbar = Text(root, "topbar");
                    var border = Text(root, "border");
                    if (theme is not ("dark" or "light") || language is not ("de" or "en") || topbar is null || border is null
                        || !HexColour().IsMatch(topbar) || !HexColour().IsMatch(border))
                    {
                        reject = "ungültige Darstellung";
                        return null;
                    }
                    return new ShellMessage(ShellKind.Appearance, theme, language, topbar, border);
                default:
                    reject = "unbekannter Typ";
                    return null;
            }
        }
        catch (JsonException)
        {
            reject = "kein JSON";
            return null;
        }
    }

    /// <summary>The message the page gets when the window changes: <c>{"v":1,"type":"window.state","maximized":bool,"active":bool}</c>.</summary>
    public static string WindowState(bool maximized, bool active) =>
        $"{{\"v\":1,\"type\":\"window.state\",\"maximized\":{(maximized ? "true" : "false")},\"active\":{(active ? "true" : "false")}}}";

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex(@"\A#[0-9A-Fa-f]{6}\z")]
    private static partial Regex HexColour();
}
