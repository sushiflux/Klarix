namespace Klarix.Api.Data;

// Process-wide Npgsql settings that must be in place before Npgsql is used at all (the move from PostgreSQL, the comparison
// with PostgreSQL at start, the design-time factory). Kept here so the rest of the app never names Npgsql.
public static class PostgresSession
{
    // The old schema stores "timestamp without time zone"; with the legacy behaviour Npgsql reads those columns as
    // DateTimeKind.Unspecified, exactly as the app always wrote and read them.
    public static void EnsureSwitch() => AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
}
