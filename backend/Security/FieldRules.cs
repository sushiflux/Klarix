using System.Text.RegularExpressions;

namespace Klarix.Api.Security;

// Single source for input limits. Request DTOs reference these constants in their attributes, and
// GET /api/auth/rules hands the same numbers to the frontend for live validation, so the client
// can never be stricter or looser than the server.
public static partial class FieldRules
{
    public const int UsernameMaxLength    = 64;
    public const int PasswordMaxLength    = 128;
    public const int DisplayNameMaxLength = 100;
    public const int EmailMaxLength       = 254;
    public const int NameMaxLength        = 200;   // account, category, goal, lender, ... names
    public const int TextMaxLength        = 2000;  // notes, descriptions, announcements
    public const int ColorMaxLength       = 32;
    public const int IconMaxLength        = 64;
    public const int CodeMaxLength        = 64;    // TOTP / recovery / setup codes
    public const int TokenMaxLength       = 256;   // opaque server-issued tokens and keys
    public const int MaxIdsPerRequest     = 1000;
    public const int SecretFieldMaxLength = 256;   // bank login / PIN

    // Savings goals, loans and budgets (the forms use the same numbers, see
    // frontend/src/pages/goals/numberRules.ts). Column limits: amounts decimal(18,2), rates decimal(6,3).
    public const int     ShortNameMaxLength = 100;                      // goal / loan name
    public const int     NotesMaxLength     = 500;
    public const decimal MaxAmount          = 1_000_000_000_000m;
    public const decimal MaxRate            = 999.999m;
    public const int     MaxIntroMonths     = 1200;
    public const int     MinYear            = 1900;
    public const int     MaxYear            = 9999;
    public const decimal MaxBudgetAmount    = 9_999_999_999_999_999.99m; // largest decimal(18,2)

    // Letters (incl. umlauts), digits and . _ - @ ; anchored with \z, not $.
    public const string UsernamePatternServer = @"\A[\p{L}\p{N}._@-]{1,64}\z";
    // Same rule for the browser (JavaScript, use with the "u" flag).
    public const string UsernamePatternClient = @"^[\p{L}\p{N}._@-]{1,64}$";

    [GeneratedRegex(UsernamePatternServer)]
    private static partial Regex UsernameRegex();

    public static string? ValidateUsername(string? username)
    {
        if (string.IsNullOrWhiteSpace(username)) return "Benutzername darf nicht leer sein.";
        var u = username.Trim();
        if (u.Length > UsernameMaxLength) return $"Benutzername darf höchstens {UsernameMaxLength} Zeichen lang sein.";
        if (!UsernameRegex().IsMatch(u)) return "Benutzername darf nur Buchstaben, Ziffern und . _ - @ enthalten.";
        return null;
    }

    public static string NormalizeUsername(string username) => username.Trim().ToUpperInvariant();
}
