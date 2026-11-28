namespace Klarix.Api.Data;

// Klarix runs on PostgreSQL only; SQL Server support was removed completely (decision 2026-11-27). DB_PROVIDER is still
// read so that an old configuration asking for SQL Server, or a value nobody understands, stops the start with one
// specific line instead of silently connecting to PostgreSQL with settings that were meant for another server.
public static class DbProviders
{
    /// <summary>Line prefix of every refusal, so operators and the tests can find it in the start log.</summary>
    public const string RefusalPrefix = "Start abgebrochen: ";

    /// <summary>
    /// Null when the DB_PROVIDER value is fine (unset, empty, "postgres" or "postgresql" in any case); otherwise the one
    /// operator log line (without the "[Klarix] " tag) that explains why the start is refused.
    /// </summary>
    public static string? StartupProblem(string? dbProviderSetting)
    {
        var value = dbProviderSetting?.Trim();
        if (string.IsNullOrEmpty(value)
            || value.Equals("postgres", StringComparison.OrdinalIgnoreCase)
            || value.Equals("postgresql", StringComparison.OrdinalIgnoreCase))
            return null;

        var shown = Printable(value);
        if (value.Equals("mssql", StringComparison.OrdinalIgnoreCase) || value.Equals("sqlserver", StringComparison.OrdinalIgnoreCase))
            return RefusalPrefix + $"SQL Server wird nicht mehr unterstützt (DB_PROVIDER={shown}). Klarix läuft nur mit PostgreSQL: " +
                   "die Daten nach PostgreSQL übertragen, dann DB_PROVIDER entfernen oder auf postgres setzen und DB_HOST, DB_USER und DB_PASSWORD angeben.";

        return RefusalPrefix + $"DB_PROVIDER={shown} ist kein gültiger Wert. Klarix läuft nur mit PostgreSQL: DB_PROVIDER entfernen oder auf postgres setzen.";
    }

    // The value comes from the environment and ends up in one log line: keep it short and free of control characters,
    // so a broken setting cannot forge further log lines.
    private static string Printable(string value)
    {
        var cleaned = new string(value.Select(c => char.IsControl(c) ? '?' : c).ToArray());
        return cleaned.Length <= 40 ? cleaned : cleaned[..40] + "…";
    }
}
