namespace Klarix.Api.Localization;

// The error texts of validation attributes ([StringLength], [Range], [MaxLength]). An attribute
// argument must be a constant, so the attribute cannot carry a Msg: it carries a key instead, in
// ErrorMessage. The framework fills the placeholders ({1} = the limit) and the model-validation
// handler (Program.cs, ModelValidation) turns "@max_length|64" into the catalogue text of the
// request's language. Keys the handler does not know become "Ungültiger Wert." / "Invalid value."
public static class ModelMsg
{
    public const string MaxLen    = "@max_length|{1}";
    public const string MaxItems  = "@max_items|{1}";
    public const string BlzDigits = "@blz_digits";

    // Null when the text is not one of our keys (a framework default).
    public static Msg? Resolve(string? errorMessage)
    {
        if (errorMessage is null || !errorMessage.StartsWith('@')) return null;
        var parts = errorMessage[1..].Split('|');
        var args = parts.Skip(1).Cast<object?>().ToArray();
        return parts[0] switch
        {
            "max_length" => Messages.Validation.MaxLength.With(args),
            "max_items"  => Messages.Validation.MaxItems.With(args),
            "blz_digits" => Messages.Validation.BankCodeDigits,
            _            => Messages.Validation.InvalidValue,
        };
    }
}
