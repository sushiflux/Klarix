using Klarix.Api.Data.Postgres;
using Npgsql;

namespace Klarix.Api.Data;

// The PostgreSQL connection of the one-time move, built from the DB_* settings (the externally documented settings of the image,
// and the Unraid template; see ImportSourceSettings).
public static class PostgresConnection
{
    // The database name used when DB_NAME is not set or empty. It stays what it was before the product rename, for good:
    // installations that never set DB_NAME hold their data in a database with this name.
    public const string LegacyDefaultDatabaseName = "fluxo";

    public const string ApplicationName = "klarix-import";

    // Long enough for the largest table of a household (the copy streams, one command per table).
    public const int CommandTimeoutSeconds = 300;

    /// <summary>
    /// Built with the provider builder, not by string interpolation: a password containing ";", "=" or quotes must neither break
    /// the string nor inject further keywords. No pooling (one connection per move), no GSS encryption attempt (it only delays
    /// the connect against servers without Kerberos).
    /// </summary>
    public static string Build(ImportSourceSettings settings, int timeoutSeconds) => new NpgsqlConnectionStringBuilder
    {
        Host = settings.Host,
        Port = settings.Port,
        Database = settings.Database,
        Username = settings.User,
        Password = settings.Password,
        Timeout = timeoutSeconds,
        CommandTimeout = CommandTimeoutSeconds,
        Pooling = false,
        GssEncryptionMode = GssEncryptionMode.Disable,
        ApplicationName = ApplicationName,
    }.ConnectionString;
}
