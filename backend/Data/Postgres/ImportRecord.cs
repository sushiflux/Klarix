using System.Text.Json;
using System.Text.Json.Serialization;
using Klarix.Api.Data.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data.Postgres;

// The import record in the moved file: SystemSettings, key "database.import", JSON. It says where the
// data came from and what they were (rows and checksum per table, as read from PostgreSQL), so every later start with DB_HOST
// can tell whether PostgreSQL changed since. No password, no connection string.
public sealed record ImportRecord
{
    public const string Key = "database.import";

    public int Schema { get; init; } = 1;
    public DateTime ImportedAt { get; init; }
    public string AppVersion { get; init; } = "";
    public ImportRecordSource Source { get; init; } = new("", 0, "", "");
    public string PostgresLastMigration { get; init; } = "";
    public int PostgresMigrationsRun { get; init; }
    public List<ImportRecordTable> Tables { get; init; } = [];
    public long TotalRows { get; init; }
    public string TotalSha256 { get; init; } = "";
    public long DurationMs { get; init; }
    public string? ReimportToken { get; init; }
    public DateTime? FirstStartCompletedAt { get; init; }
    public bool ActivityLogged { get; init; }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string ToJson() => JsonSerializer.Serialize(this with
    {
        ImportedAt = DateTime.SpecifyKind(ImportedAt, DateTimeKind.Utc),
        FirstStartCompletedAt = FirstStartCompletedAt is { } f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : null,
    }, Json);

    /// <summary>The record, or null when the text is not a readable record.</summary>
    public static ImportRecord? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var record = JsonSerializer.Deserialize<ImportRecord>(json, Json);
            return record is { Schema: >= 1, Tables: not null } ? record : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>"yyyy-MM-dd HH:mm UTC", as the log lines name the time of the move.</summary>
    [JsonIgnore]
    public string ImportedAtText =>
        DateTime.SpecifyKind(ImportedAt, DateTimeKind.Utc).ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture);

    // ---------- storage ----------

    /// <summary>Reads the record from a database file outside EF Core (before migrations, or from a file that is not in use yet).</summary>
    public static async Task<(bool Present, ImportRecord? Record)> ReadAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using (var exists = connection.CreateCommand())
        {
            exists.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SystemSettings';";
            if (Convert.ToInt64(await exists.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) == 0)
                return (false, null);
        }
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"Value\" FROM \"SystemSettings\" WHERE \"Key\" = $key;";
        command.Parameters.AddWithValue("$key", Key);
        return await command.ExecuteScalarAsync(cancellationToken) is string json ? (true, Parse(json)) : (false, null);
    }

    /// <summary>Inserts or replaces the record in a database file outside EF Core.</summary>
    public async Task WriteAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO \"SystemSettings\" (\"Key\", \"Value\") VALUES ($key, $value) ON CONFLICT(\"Key\") DO UPDATE SET \"Value\" = excluded.\"Value\";";
        command.Parameters.AddWithValue("$key", Key);
        command.Parameters.AddWithValue("$value", ToJson());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>The tracked settings row of the record in a context of the app (after the start migrations), or null.</summary>
    public static Task<SystemSetting?> RowAsync(AppDbContext db, CancellationToken cancellationToken) =>
        db.SystemSettings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
}

public sealed record ImportRecordSource(string Host, int Port, string Database, string User)
{
    [JsonIgnore]
    public string Display => $"{Host}:{Port.ToString(System.Globalization.CultureInfo.InvariantCulture)}/{Database}";
}

public sealed record ImportRecordTable(string Name, long Rows, string Sha256);
