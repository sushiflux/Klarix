using Microsoft.Extensions.Logging;

namespace Klarix.Api.Data;

// While Klarix creates or migrates the database at start, EF Core logs an Error for the very
// first connection attempt when the database does not exist yet ("An error occurred using the
// connection to database ..."). That is the normal path of a first start, not a failure, so the
// line is hidden during the migration step. A database that really cannot be reached makes
// MigrateAsync throw; Program.cs then logs one explicit line with the cause. After start-up the
// gate is closed and connection errors are logged as usual.
public static class StartupLogGate
{
    public const string ConnectionCategory = "Microsoft.EntityFrameworkCore.Database.Connection";

    private static volatile bool _migrating;

    public static void Begin() => _migrating = true;
    public static void End() => _migrating = false;

    // Replaces the minimum level (Warning, from appsettings) of the connection category: a
    // category filter function overrides the configured level, so the Warning floor is kept here.
    public static bool Allow(LogLevel level) =>
        level >= LogLevel.Warning && !(_migrating && level == LogLevel.Error);
}
