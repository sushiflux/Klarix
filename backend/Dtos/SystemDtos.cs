namespace Klarix.Api.Dtos;

// Answers of the system endpoints of the admin area. Optional parts are null when unknown and
// then missing from the JSON (the app writes no null properties). Sizes are bytes; the interface formats them.

public record ConnectionDto(string Provider, string File, bool ReadOnly);

public record BackupItemDto(string File, string Kind, DateTime CreatedAt, long SizeBytes);

public record BackupListDto(string Folder, IReadOnlyList<BackupItemDto> Items);

public record BackupErrorDto(string Code, string Message, DateTime At);

public record BackupStatsDto(string Folder, int Count, BackupItemDto? Last, BackupErrorDto? LastError);

public record ImportStatsDto(DateTime ImportedAt, string Source, int Tables, long Rows, bool? PostgresUnchanged);

public record DbStatsDto(
    string Provider,
    string SqliteVersion,
    string File,
    long DbSizeBytes,
    long WalSizeBytes,
    string JournalMode,
    string Synchronous,
    int PageSizeBytes,
    long FreePages,
    DateTime? LastCheckpointAt,
    string? StorageWarning,
    BackupStatsDto Backups,
    ImportStatsDto? Import);
