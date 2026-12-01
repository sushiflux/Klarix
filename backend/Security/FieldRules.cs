using System.Text;
using System.Text.RegularExpressions;
using Klarix.Api.Localization;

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

    // Letters (incl. umlauts), digits and . _ - @ ; anchored with \z, not $. The lookahead refuses the four
    // Hangul filler letters (U+115F, U+1160, U+3164, U+FFA0): they are letters (category Lo) that render as
    // nothing, so a name made of or ending in one would be invisible or look like another name. It is part of
    // the pattern (not a second check) so the browser gets the same rule from GET /api/auth/rules.
    public const string UsernamePatternServer = @"\A(?!.*[ᅟᅠㅤﾠ])[\p{L}\p{N}._@-]{1,64}\z";
    // Same rule for the browser (JavaScript, use with the "u" flag).
    public const string UsernamePatternClient = @"^(?!.*[ᅟᅠㅤﾠ])[\p{L}\p{N}._@-]{1,64}$";

    [GeneratedRegex(UsernamePatternServer)]
    private static partial Regex UsernameRegex();

    // Canonical form of a user name: trimmed and Unicode-normalized (NFKC). Compatibility look-alikes
    // such as fullwidth letters ("ｐｔ-bert"), circled or mathematical letters and decomposed umlauts
    // ("e" + combining diaeresis) become the plain character, so they cannot exist next to the
    // plain name. This is the form that is validated, stored and signed in with. Input that is not
    // valid Unicode (lone surrogates) cannot be normalized; it is returned trimmed and then fails the
    // pattern check, instead of throwing.
    public static string CanonicalUsername(string? username)
    {
        var trimmed = (username ?? "").Trim();
        try
        {
            // Trim again: NFKC maps some separators (e.g. U+3000 ideographic space) to a plain space.
            return trimmed.Normalize(NormalizationForm.FormKC).Trim();
        }
        catch (ArgumentException)
        {
            return trimmed;
        }
    }

    // The uniqueness key (Users.NormalizedUsername): canonical form, case-insensitive. ToUpperInvariant
    // leaves three case pairs apart that readers see as the same letter, so they are folded first: dotless
    // i (U+0131) and dotted capital I (U+0130) with the plain i, capital sharp s (U+1E9E) with ß.
    public static string NormalizeUsername(string username) =>
        CanonicalUsername(username).Replace('ı', 'i').Replace('İ', 'I').Replace('ẞ', 'ß').ToUpperInvariant();

    // The one username check (empty, length, characters, scripts), run on the canonical form. The
    // length is counted after normalization because NFKC can expand a character into several.
    // Null = the name is acceptable; use CanonicalUsername(...) for the value to store.
    public static AppError? CheckUsername(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return new AppError(ErrorCodes.UsernameInvalid, Messages.Users.UsernameEmpty);
        var u = CanonicalUsername(username);
        if (u.Length == 0)
            return new AppError(ErrorCodes.UsernameInvalid, Messages.Users.UsernameEmpty);
        if (u.Length > UsernameMaxLength)
            return new AppError(ErrorCodes.UsernameInvalid, Messages.Users.UsernameTooLong.With(UsernameMaxLength));
        if (!UsernameRegex().IsMatch(u))
            return new AppError(ErrorCodes.UsernameInvalid, Messages.Users.UsernameCharacters);
        if (MixesScripts(u))
            return new AppError(ErrorCodes.UsernameMixedScripts, Messages.Users.UsernameMixedScripts);
        return null;
    }

    public static Msg? ValidateUsername(string? username) => CheckUsername(username)?.Message;

    // True when the letters of the name come from more than one script. ASCII digits and the allowed
    // punctuation (. _ @ -) belong to no script; every other digit (Arabic-Indic, Devanagari, Ethiopic,
    // the ideographic zero U+3007 ...) counts with the script of its block, because some of them look
    // like a dot or a letter. German umlauts and ß are Latin. The phonetic and rare Latin blocks (IPA,
    // phonetic extensions, Latin Extended-C/D/E) are a group of their own, so "cɑrla" does not pass as
    // Latin next to "carla". Scripts that are normally written together form one group (Han, kana,
    // Hangul and Bopomofo: "CJK"); every script not listed below counts as "other", so Latin next to
    // e.g. Cherokee is refused too.
    public static bool MixesScripts(string name)
    {
        ScriptGroup? first = null;
        foreach (var rune in name.EnumerateRunes())
        {
            if (!Rune.IsLetter(rune) && !(Rune.IsNumber(rune) && !rune.IsAscii)) continue;
            var group = ScriptOf(rune.Value);
            if (first is null) first = group;
            else if (first != group) return true;
        }
        return false;
    }

    private enum ScriptGroup { Latin, LatinPhonetic, Greek, Cyrillic, Armenian, Hebrew, Arabic, Cjk, Other }

    private static ScriptGroup ScriptOf(int c) => c switch
    {
        (>= 0x0041 and <= 0x005A) or (>= 0x0061 and <= 0x007A) or 0x00AA or 0x00BA
            or (>= 0x00C0 and <= 0x024F) or (>= 0x1E00 and <= 0x1EFF) or 0x2071 or 0x207F
            or (>= 0x2090 and <= 0x209C) or 0x212A or 0x212B or 0x2132 or 0x214E
            or (>= 0x2160 and <= 0x2188) or (>= 0xFB00 and <= 0xFB06)
            or (>= 0xFF21 and <= 0xFF3A) or (>= 0xFF41 and <= 0xFF5A) => ScriptGroup.Latin,
        // IPA Extensions, Phonetic Extensions (without the Greek and Cyrillic letters inside them), Latin
        // Extended-C, -D and -E (without the Greek letter): many look exactly like plain Latin letters.
        (>= 0x0250 and <= 0x02AF) or (>= 0x1D00 and <= 0x1D25) or (>= 0x1D2C and <= 0x1D5C)
            or (>= 0x1D62 and <= 0x1D65) or (>= 0x1D6B and <= 0x1D77) or (>= 0x1D79 and <= 0x1DBE)
            or (>= 0x2C60 and <= 0x2C7F) or (>= 0xA722 and <= 0xA787) or (>= 0xA78B and <= 0xA7FF)
            or (>= 0xAB30 and <= 0xAB5A) or (>= 0xAB5C and <= 0xAB64) => ScriptGroup.LatinPhonetic,
        (>= 0x0370 and <= 0x03E1) or (>= 0x03F0 and <= 0x03FF) or (>= 0x1D26 and <= 0x1D2A)
            or (>= 0x1D5D and <= 0x1D61) or (>= 0x1D66 and <= 0x1D6A) or 0x1DBF
            or (>= 0x1F00 and <= 0x1FFF) or 0x2126 or 0xAB65 => ScriptGroup.Greek,
        (>= 0x0400 and <= 0x052F) or (>= 0x1C80 and <= 0x1C8F) or 0x1D2B or 0x1D78
            or (>= 0x2DE0 and <= 0x2DFF) or (>= 0xA640 and <= 0xA69F) => ScriptGroup.Cyrillic,
        (>= 0x0530 and <= 0x058F) or (>= 0xFB13 and <= 0xFB17) => ScriptGroup.Armenian,
        (>= 0x0590 and <= 0x05FF) or (>= 0xFB1D and <= 0xFB4F) => ScriptGroup.Hebrew,
        (>= 0x0600 and <= 0x06FF) or (>= 0x0750 and <= 0x077F) or (>= 0x0870 and <= 0x08FF)
            or (>= 0xFB50 and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF) => ScriptGroup.Arabic,
        (>= 0x1100 and <= 0x11FF) or (>= 0x2E80 and <= 0x2FDF) or 0x3005 or 0x3007
            or (>= 0x3021 and <= 0x3029) or (>= 0x3031 and <= 0x3035) or (>= 0x3038 and <= 0x303C)
            or (>= 0x3041 and <= 0x30FF) or (>= 0x3105 and <= 0x312F) or (>= 0x3131 and <= 0x318E)
            or (>= 0x31A0 and <= 0x31FF) or (>= 0x3400 and <= 0x4DBF) or (>= 0x4E00 and <= 0x9FFF)
            or (>= 0xA960 and <= 0xA97F) or (>= 0xAC00 and <= 0xD7FF) or (>= 0xF900 and <= 0xFAFF)
            or (>= 0xFF66 and <= 0xFFDC) or (>= 0x20000 and <= 0x323AF) => ScriptGroup.Cjk,
        _ => ScriptGroup.Other,
    };
}
