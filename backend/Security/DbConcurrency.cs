using System.Data;
using Klarix.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Security;

// Runs a check-then-write in one SERIALIZABLE transaction ("last admin", first-run setup), so two
// concurrent requests cannot both pass the check. PostgreSQL reports the losing transaction as
// SQLSTATE 40001 (serialization failure) or 40P01 (deadlock); those are retried a few times before
// giving up with a concrete error.
public static class DbConcurrency
{
    public sealed class ConcurrentChangeException(Exception inner)
        : Exception("Concurrent change could not be serialized.", inner);

    public static async Task<T> RunSerializableAsync<T>(
        IDbContextFactory<AppDbContext> factory, Func<AppDbContext, Task<T>> work, int attempts = 4)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var db = await factory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var result = await work(db);
                await tx.CommitAsync();
                return result;
            }
            catch (Exception ex) when (IsSerializationFailure(ex))
            {
                try { await tx.RollbackAsync(); } catch { /* connection may already be broken */ }
                if (attempt >= attempts) throw new ConcurrentChangeException(ex);
                await Task.Delay(Random.Shared.Next(10, 40) * attempt);
            }
        }
    }

    public static bool IsSerializationFailure(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is Npgsql.PostgresException { SqlState: "40001" or "40P01" }) return true;
        }
        return false;
    }

    public static bool IsUniqueViolation(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is Npgsql.PostgresException { SqlState: "23505" }) return true;
        }
        return false;
    }
}
