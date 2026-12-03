namespace Klarix.Api.Security;

// Refuses to start with a missing, short or publicly known signing/encryption secret. The
// repository's appsettings.json carries no secrets at all; Docker (entrypoint.sh), the Windows
// program (its protected key store) and the dev start script generate per-installation values. Running with a value
// that anyone can read in the repo would let them forge admin tokens or decrypt bank PINs.
public static class SecretsGuard
{
    public const int MinLength = 32;

    // Values that shipped in this repository or its installers at some point.
    private static readonly string[] KnownPublicValues =
    [
        "CHANGE-THIS-TO-A-RANDOM-SECRET-MIN-32-CHARS-FOR-PRODUCTION!!",
        "CHANGE-THIS-TO-A-RANDOM-SECRET-FOR-BANK-CREDENTIALS-32+",
        "CHANGE-THIS-TO-A-RANDOM-SECRET-MIN-32-CHARS!!",
        "CHANGE_ME_mindestens_32_zeichen_zufaelliger_wert",
        // Kept under its original spelling for good: installers shipped this exact value, so it must stay on the
        // blocklist (a renamed entry would let old installations that still carry it pass the check).
        "FluxoFallback-ReinstallRequired-000000000000",
    ];

    public static IReadOnlyList<string> Problems(IConfiguration config)
    {
        var problems = new List<string>();
        Check(config["Jwt:Secret"], "Jwt:Secret (Umgebungsvariable Jwt__Secret)", problems);
        var before = problems.Count;
        Check(config["Encryption:Key"], "Encryption:Key (Umgebungsvariable Encryption__Key)", problems);
        if (problems.Count > before && !string.IsNullOrWhiteSpace(config["Encryption:Key"]))
            problems.Add("Hinweis: Wurden mit dem bisherigen Encryption:Key schon Bank-Zugangsdaten gespeichert, den bisherigen Wert " +
                         "zusätzlich als Encryption__PreviousKey setzen. Klarix verschlüsselt sie beim Start mit dem neuen Schlüssel um.");
        return problems;
    }

    private static void Check(string? value, string name, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(value))
            problems.Add($"{name} ist nicht gesetzt.");
        else if (value.Length < MinLength)
            problems.Add($"{name} ist zu kurz ({value.Length} Zeichen, mindestens {MinLength}).");
        else if (value.StartsWith("CHANGE", StringComparison.OrdinalIgnoreCase) ||
                 KnownPublicValues.Contains(value, StringComparer.Ordinal))
            problems.Add($"{name} ist ein öffentlich bekannter Platzhalter und muss ersetzt werden.");
    }
}
