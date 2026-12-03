namespace Klarix.Api.Data;

// PostgreSQL error classification for DbConcurrency, kept in this folder so the rest of the app never names Npgsql. Removed
// together with the PostgreSQL move code.
public static class PostgresErrors
{
    // 40001 serialization failure, 40P01 deadlock.
    public static bool IsSerializationFailure(Exception ex) => ex is Npgsql.PostgresException { SqlState: "40001" or "40P01" };

    // 23505 unique violation.
    public static bool IsUniqueViolation(Exception ex) => ex is Npgsql.PostgresException { SqlState: "23505" };
}
