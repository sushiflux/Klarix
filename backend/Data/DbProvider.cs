namespace Klarix.Api.Data;

// Klarix keeps its data in the SQLite file klarix.db in the data folder (decision 2026-12-03); SQL Server support was removed
// earlier (2026-11-27). DB_PROVIDER is still read so that an old configuration asking for SQL Server, or a value nobody
// understands, stops the start with one specific line, and an old "postgres" value is accepted with a note.
public static class DbProviders
{
    /// <summary>Line prefix of every refusal, so operators and the tests can find it in the start log.</summary>
    public const string RefusalPrefix = "Start abgebrochen: ";

    private const string WhereTheDataIs = "Klarix speichert seine Daten in der SQLite-Datei klarix.db im Datenordner; DB_PROVIDER entfernen.";

    /// <summary>
    /// Null when the DB_PROVIDER value is fine (unset, empty, "sqlite", "postgres" or "postgresql" in any case); otherwise the
    /// one operator log line (without the "[Klarix] " tag) that explains why the start is refused.
    /// </summary>
    public static string? StartupProblem(string? dbProviderSetting)
    {
        var value = dbProviderSetting?.Trim();
        if (string.IsNullOrEmpty(value) || value.Equals("sqlite", StringComparison.OrdinalIgnoreCase) || IsPostgres(value))
            return null;

        var shown = Printable(value);
        if (value.Equals("mssql", StringComparison.OrdinalIgnoreCase) || value.Equals("sqlserver", StringComparison.OrdinalIgnoreCase))
            return RefusalPrefix + $"SQL Server wird nicht mehr unterstützt (DB_PROVIDER={shown}). " + WhereTheDataIs;

        return RefusalPrefix + $"DB_PROVIDER={shown} ist kein gültiger Wert. " + WhereTheDataIs;
    }

    /// <summary>
    /// The information line for an old "postgres"/"postgresql" value (logged once at start), otherwise null.
    /// </summary>
    public static string? ObsoleteNotice(string? dbProviderSetting)
    {
        var value = dbProviderSetting?.Trim();
        if (string.IsNullOrEmpty(value) || !IsPostgres(value)) return null;
        return $"DB_PROVIDER={Printable(value)} wird nicht mehr gebraucht und ignoriert: Klarix nutzt die SQLite-Datei im Datenordner " +
               "(PostgreSQL nur noch für die einmalige Übernahme über DB_HOST).";
    }

    private static bool IsPostgres(string value) =>
        value.Equals("postgres", StringComparison.OrdinalIgnoreCase) || value.Equals("postgresql", StringComparison.OrdinalIgnoreCase);

    // The value comes from the environment and ends up in one log line: keep it short and free of control characters,
    // so a broken setting cannot forge further log lines.
    private static string Printable(string value)
    {
        var cleaned = new string(value.Select(c => char.IsControl(c) ? '?' : c).ToArray());
        return cleaned.Length <= 40 ? cleaned : cleaned[..40] + "…";
    }
}
