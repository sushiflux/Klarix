using System.Reflection;
using System.Text.RegularExpressions;
using Klarix.Api.Localization;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Localization;

// The catalogue (Messages) is the one place every user-facing API text lives in. These checks keep it
// complete: no text without its English version, no placeholder lost or invented in translation, no
// German left in an English text, and no validation attribute that still carries a literal German text.
public partial class MessagesCatalogueTests
{
    // Texts that read the same in both languages on purpose (none so far).
    private static readonly HashSet<string> SameInBothLanguages = [];

    // Words that only occur in German texts; none of them may appear in an English one.
    private static readonly string[] GermanWords =
    [
        "nicht", "bitte", "oder", "und", "der", "die", "das", "ist", "sind", "wird", "kann", "muss", "darf",
        "für", "dein", "deine", "deinem", "deinen", "Benutzername", "Passwort", "Konto", "Zeichen", "Bank-Server",
        "Fehler", "Anfrage", "Sitzung",
    ];

    [GeneratedRegex(@"\{(\d+)(?::[^}]*)?\}")]
    private static partial Regex Placeholder();

    private static IEnumerable<(string Name, Msg Message)> AllMessages(Type? container = null)
    {
        container ??= typeof(Messages);
        foreach (var field in container.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(Msg)))
            yield return ($"{container.FullName!.Replace("Klarix.Api.Localization.", "").Replace('+', '.')}.{field.Name}", (Msg)field.GetValue(null)!);
        foreach (var nested in container.GetNestedTypes(BindingFlags.Public | BindingFlags.Static))
            foreach (var inner in AllMessages(nested))
                yield return inner;
    }

    private static string[] Indices(string text) =>
        Placeholder().Matches(text).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void The_catalogue_is_found_and_not_trivially_small()
    {
        Assert.True(AllMessages().Count() > 150, $"only {AllMessages().Count()} messages found; did the reflection stop at a nested class?");
        Assert.Equal(AllMessages().Count(), AllMessages().Select(m => m.Name).Distinct().Count());
    }

    [Fact]
    public void Every_message_has_a_German_and_an_English_text()
    {
        var missing = AllMessages().Where(m => string.IsNullOrWhiteSpace(m.Message.De) || string.IsNullOrWhiteSpace(m.Message.En)).Select(m => m.Name);
        Assert.Empty(missing);
    }

    [Fact]
    public void The_English_text_is_a_translation_not_a_copy_of_the_German_one()
    {
        var copies = AllMessages().Where(m => m.Message.En == m.Message.De && !SameInBothLanguages.Contains(m.Name)).Select(m => m.Name);
        Assert.Empty(copies);
    }

    [Fact]
    public void Both_languages_use_the_same_placeholders()
    {
        var mismatched = AllMessages()
            .Where(m => !Indices(m.Message.De).SequenceEqual(Indices(m.Message.En)))
            .Select(m => $"{m.Name}: de {string.Join(",", Indices(m.Message.De))} / en {string.Join(",", Indices(m.Message.En))}");
        Assert.Empty(mismatched);
    }

    [Fact]
    public void The_English_text_contains_no_German()
    {
        var offenders = new List<string>();
        foreach (var (name, message) in AllMessages())
        {
            if (message.En.Any(c => "äöüÄÖÜß".Contains(c)))
                offenders.Add($"{name}: umlaut or ß in the English text");
            // "Klarix", host names and format specifiers are not words; only whole German words count.
            foreach (var word in GermanWords)
                if (Regex.IsMatch(message.En, $@"(?<![\w-]){Regex.Escape(word)}(?![\w-])", RegexOptions.IgnoreCase))
                    offenders.Add($"{name}: German word \"{word}\" in the English text");
        }
        Assert.Empty(offenders);
    }

    [Fact]
    public void Every_message_can_be_written_in_both_languages_with_its_values_bound()
    {
        foreach (var (name, message) in AllMessages())
        {
            var count = Indices(message.De).Length;
            var bound = count == 0 ? message : message.With(Enumerable.Range(0, count).Select(_ => (object?)"X").ToArray());
            foreach (var language in Enum.GetValues<UiLanguage>())
            {
                var text = bound.In(language);
                Assert.False(string.IsNullOrWhiteSpace(text), $"{name} ({language})");
                Assert.DoesNotMatch(@"\{\d", text);   // no placeholder left unbound
                if (count > 0) Assert.Contains("X", text);
            }
        }
    }

    [Fact]
    public void A_text_does_not_mix_up_the_two_languages_by_ending_differently()
    {
        // A sentence that ends with a full stop in one language but not in the other is a sign of a half-finished translation.
        var offenders = AllMessages()
            .Where(m => m.Message.De.EndsWith('.') != m.Message.En.EndsWith('.'))
            .Select(m => m.Name);
        Assert.Empty(offenders);
    }

    [Fact]
    public void The_texts_of_validation_attributes_are_keys_of_the_catalogue_never_literal_text()
    {
        // [StringLength(..., ErrorMessage = "...")] would put a German-only text into the response; ModelMsg keys are resolved per request.
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "backend"), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                                 !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(file);
            if (Regex.IsMatch(text, "ErrorMessage\\s*=\\s*\""))
                offenders.Add(Path.GetRelativePath(RepoPaths.Root, file));
        }
        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData(ModelMsg.MaxLen, "64", "Höchstens 64 Zeichen erlaubt.", "At most 64 characters allowed.")]
    [InlineData(ModelMsg.MaxItems, "1000", "Höchstens 1000 Einträge pro Anfrage.", "At most 1000 entries per request.")]
    [InlineData(ModelMsg.BlzDigits, "", "Die Bankleitzahl hat höchstens 8 Ziffern.", "The bank code has at most 8 digits.")]
    public void An_attribute_key_resolves_to_the_catalogue_text_in_both_languages(string key, string limit, string german, string english)
    {
        // The framework fills {1} with the limit before the handler sees the text.
        var filled = string.Format(System.Globalization.CultureInfo.InvariantCulture, key, "Field", limit);
        var message = ModelMsg.Resolve(filled);
        Assert.NotNull(message);
        Assert.Equal(german, message!.In(UiLanguage.De));
        Assert.Equal(english, message.In(UiLanguage.En));
    }

    [Fact]
    public void A_framework_default_text_is_not_one_of_our_keys()
    {
        Assert.Null(ModelMsg.Resolve("The Username field is required."));
        Assert.Null(ModelMsg.Resolve(null));
        Assert.Equal("Invalid value.", ModelMsg.Resolve("@unknown_key")!.In(UiLanguage.En));
    }
}
