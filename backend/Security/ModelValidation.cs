using Klarix.Api.Localization;

namespace Klarix.Api.Security;

// Turns MVC model-state errors into field messages of the catalogue (written in the request's language
// when the response goes out). Our own attributes carry a key (ModelMsg); framework defaults (English,
// possibly with type names) are replaced.
internal static class ModelValidation
{
    public static Dictionary<string, Msg> Fields(
        Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary state, IReadOnlySet<string> bodyParameters)
    {
        var fields = new Dictionary<string, Msg>(StringComparer.Ordinal);
        foreach (var (key, entry) in state)
        {
            if (entry.Errors.Count == 0) continue;
            var error = entry.Errors[0];
            // An error on the body parameter itself means the body is missing or not valid JSON.
            if (bodyParameters.Contains(key) || key is "" or "$")
            {
                fields[""] = Messages.Validation.BodyNotJson;
                continue;
            }
            fields[FieldName(key)] = Translate(error.ErrorMessage, error.Exception is not null);
        }
        if (fields.Count == 0) fields[""] = Messages.Validation.RequestInvalid;
        return fields;
    }

    // "$.amount" / "Amount" / "req.Amount" / "Items[0].Name" → "amount" / "items[0].name".
    private static string FieldName(string key)
    {
        var k = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
        return string.Join('.', k.Split('.').Select(p => p.Length > 0 ? char.ToLowerInvariant(p[0]) + p[1..] : p));
    }

    private static Msg Translate(string message, bool fromException)
    {
        if (fromException || string.IsNullOrWhiteSpace(message)) return Messages.Validation.InvalidValue;
        if (ModelMsg.Resolve(message) is { } own) return own;
        if (message.Contains("field is required", StringComparison.Ordinal) || message.Contains("is required.", StringComparison.Ordinal))
            return Messages.Validation.RequiredMissing;
        // Any other framework default (English, with type or property names) says nothing the user can use.
        return Messages.Validation.InvalidValue;
    }
}
