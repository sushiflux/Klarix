using System.Text.Json;
using System.Text.Json.Serialization;

namespace Klarix.Api.Data.Sqlite;

// klarix-database.json next to klarix.db: "this data folder has had a Klarix database". It survives when klarix.db goes
// missing (deleted, moved away, a failed restore), so the next start refuses to begin again with an empty database
// (DatabaseStartup, row R8) instead of silently losing everything. kind is "new" or "import" (moved from PostgreSQL).
public sealed record DatabaseMarker(
    int Schema,
    string Kind,
    DateTime CreatedAt,
    string AppVersion,
    string? ImportedFrom = null)
{
    public const string KindNew = "new";
    public const string KindImport = "import";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    public static DatabaseMarker New(string appVersion, DateTime createdAtUtc) => new(1, KindNew, createdAtUtc, appVersion);

    public static DatabaseMarker Import(string appVersion, DateTime createdAtUtc, string importedFrom) =>
        new(1, KindImport, createdAtUtc, appVersion, importedFrom);

    /// <summary>The marker in the file, or null when the file is missing or unreadable.</summary>
    public static DatabaseMarker? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var marker = JsonSerializer.Deserialize<DatabaseMarker>(File.ReadAllText(path), Json);
            return marker is { Kind.Length: > 0 } ? marker : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public Task WriteAsync(string path, CancellationToken cancellationToken = default) =>
        SecureFiles.WriteAtomicAsync(path, JsonSerializer.Serialize(this with { CreatedAt = DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc) }, Json) + "\n", cancellationToken);
}
