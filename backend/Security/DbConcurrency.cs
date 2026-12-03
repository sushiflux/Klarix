using System.Data;
using Klarix.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Klarix.Api.Security;

// Runs a check-then-write in one SERIALIZABLE transaction ("last admin", first-run setup), so two concurrent requests cannot
// both pass the check. On SQLite, Microsoft.Data.Sqlite starts every transaction with BEGIN IMMEDIATE: the write lock is taken
// at the start, so check and write are serialized and a second writer waits (busy timeout, 30 s) until the first committed.
// A writer that still cannot get the lock sees SQLITE_BUSY or SQLITE_LOCKED, already when the transaction begins; those are
// retried a few times before giving up with a concrete error. The PostgreSQL codes stay recognized as long as the move from PostgreSQL is part of the app.
public static class DbConcurrency
{
    // Primary SQLite result codes (extended codes such as 517 SQLITE_BUSY_SNAPSHOT carry the primary code in their low byte,
    // and SqliteException.SqliteErrorCode is the primary code).
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteConstraint = 19;
    // Extended codes of SQLITE_CONSTRAINT for a unique index and a primary key.
    private const int SqliteConstraintPrimaryKey = 1555;
    private const int SqliteConstraintUnique = 2067;

    public sealed class ConcurrentChangeException(Exception inner)
        : Exception("Concurrent change could not be serialized.", inner);

    public static async Task<T> RunSerializableAsync<T>(
        IDbContextFactory<AppDbContext> factory, Func<AppDbContext, Task<T>> work, int attempts = 4)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var db = await factory.CreateDbContextAsync();
            IDbContextTransaction? tx = null;
            try
            {
                // Inside the try: on SQLite BEGIN IMMEDIATE is where a writer that waits longer than the busy timeout fails.
                tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var result = await work(db);
                await tx.CommitAsync();
                return result;
            }
            catch (Exception ex) when (IsSerializationFailure(ex))
            {
                if (tx is not null)
                    try { await tx.RollbackAsync(); } catch { /* connection may already be broken */ }
                if (attempt >= attempts) throw new ConcurrentChangeException(ex);
                await Task.Delay(Random.Shared.Next(10, 40) * attempt);
            }
            finally
            {
                if (tx is not null) await tx.DisposeAsync();
            }
        }
    }

    public static bool IsSerializationFailure(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqliteException sqlite && (sqlite.SqliteErrorCode & 0xFF) is SqliteBusy or SqliteLocked) return true;
            if (PostgresErrors.IsSerializationFailure(ex)) return true;
        }
        return false;
    }

    public static bool IsUniqueViolation(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqliteException
                {
                    SqliteErrorCode: SqliteConstraint,
                    SqliteExtendedErrorCode: SqliteConstraintUnique or SqliteConstraintPrimaryKey,
                }) return true;
            if (PostgresErrors.IsUniqueViolation(ex)) return true;
        }
        return false;
    }
}
