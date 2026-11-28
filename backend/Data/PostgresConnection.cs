using Npgsql;

namespace Klarix.Api.Data;

// Builds the PostgreSQL connection string from the DB_* settings (the externally documented contract of the image,
// the installer and the Unraid template).
public static class PostgresConnection
{
    // The database name used when DB_NAME is not set. It stays what it was before the product rename, for good:
    // installations that never set DB_NAME hold their data in a database with this name, and the start would create a
    // missing database (MigrateAsync), so a changed default would silently open an empty one. New templates and
    // installers write DB_NAME explicitly instead of relying on this default.
    public const string LegacyDefaultDatabaseName = "fluxo";

    // Null when DB_HOST is not set (the connection then comes from ConnectionStrings:DefaultConnection).
    public static string? FromSettings(IConfiguration config)
    {
        var host = config["DB_HOST"];
        if (string.IsNullOrEmpty(host)) return null;

        // Built with the provider builder, not by string interpolation: a password containing
        // ";", "=" or quotes must neither break the string nor inject further keywords.
        var portText = config["DB_PORT"] ?? "5432";
        if (!int.TryParse(portText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            throw new InvalidOperationException($"DB_PORT ist keine gültige Portnummer (1-65535): \"{portText}\".");
        return new NpgsqlConnectionStringBuilder
        {
            Host     = host,
            Port     = port,
            Database = config["DB_NAME"] ?? LegacyDefaultDatabaseName,
            Username = config["DB_USER"] ?? "",
            Password = config["DB_PASSWORD"] ?? "",
        }.ConnectionString;
    }
}
