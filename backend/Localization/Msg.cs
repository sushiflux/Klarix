using System.Globalization;

namespace Klarix.Api.Localization;

// The languages the API can answer in. Every user-facing text of an API response exists in each of them.
public enum UiLanguage { De, En }

// Picks the response language of a request from its Accept-Language header. The client sends the UI
// language ("de" or "en"); a browser default such as "en-US,en;q=0.9,de;q=0.8" works as well. A
// missing, empty, unparsable or unsupported value gives German, which is what the API always
// answered before the header existed.
public static class UiLanguages
{
    public const string HeaderName = "Accept-Language";
    public const UiLanguage Default = UiLanguage.De;

    // A malicious client may send a very long header; only the first entries count.
    private const int MaxEntries = 16;

    public static UiLanguage Resolve(HttpContext? context) =>
        context is null ? Default : Resolve(context.Request.Headers.AcceptLanguage.ToString());

    // The supported language with the highest q-value wins (ties: the one listed first). Only the
    // primary subtag counts ("en-GB" is English). q=0 means "not acceptable". "*" and other
    // languages are ignored.
    public static UiLanguage Resolve(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return Default;

        UiLanguage? best = null;
        var bestQuality = 0.0;
        foreach (var entry in header.Split(',', MaxEntries, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(';', StringSplitOptions.TrimEntries);
            var primary = parts[0].Split('-', 2)[0];
            UiLanguage? language =
                primary.Equals("de", StringComparison.OrdinalIgnoreCase) ? UiLanguage.De :
                primary.Equals("en", StringComparison.OrdinalIgnoreCase) ? UiLanguage.En : null;
            if (language is null) continue;

            var quality = 1.0;
            foreach (var parameter in parts.Skip(1))
            {
                if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase) &&
                    double.TryParse(parameter.AsSpan(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var q))
                    quality = q;
            }
            if (quality > bestQuality) { best = language; bestQuality = quality; }
        }
        return best ?? Default;
    }

    public static string Code(UiLanguage language) => language == UiLanguage.En ? "en" : "de";
}

// One user-facing API text in every supported language. Services and controllers do not know the
// language of the request: they hand a Msg to the error writer (ApiError), which picks the text
// by the Accept-Language header. All texts live in Messages (Localization/Messages.*.cs), so the
// catalogue is the one place to review and the completeness test covers it; no API accepts a plain
// string as an error message, so a German-only text does not compile.
//
// A text with values uses numbered placeholders ("{0}", "{1:0.###}") in both languages; With(...)
// supplies the values. A value that is itself a Msg is resolved in the language of its parent, so
// a sentence can be built from catalogue parts. Values are formatted culture-invariant, like the
// texts always were.
public sealed class Msg
{
    public string De { get; }
    public string En { get; }
    public IReadOnlyList<object?> Args { get; }

    public Msg(string de, string en) : this(de, en, []) { }

    // A text that is the same in every language because someone else wrote it: the maintenance
    // notice an administrator typed, or the wording of a bank. Never for texts of the app itself;
    // those belong in Messages.
    public static Msg Verbatim(string text) => new(text, text);

    private Msg(string de, string en, IReadOnlyList<object?> args)
    {
        De = de;
        En = en;
        Args = args;
    }

    // The same text with its placeholders bound to these values.
    public Msg With(params object?[] args) => new(De, En, args);

    public string In(UiLanguage language)
    {
        var template = language == UiLanguage.En ? En : De;
        if (Args.Count == 0) return template;
        var values = new object?[Args.Count];
        for (var i = 0; i < values.Length; i++)
            values[i] = Args[i] is Msg inner ? inner.In(language) : Args[i];
        return string.Format(CultureInfo.InvariantCulture, template, values);
    }

    // German, the fallback language: what a log line or a test without a request sees.
    public override string ToString() => In(UiLanguage.De);
}
