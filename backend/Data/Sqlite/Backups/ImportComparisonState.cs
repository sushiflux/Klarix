namespace Klarix.Api.Data.Sqlite.Backups;

/// <summary>
/// What the comparison with PostgreSQL at this start found, for the admin page (db-stats import.postgresUnchanged). The move
/// from PostgreSQL sets it after its comparison: true when PostgreSQL is unchanged since the move, false when it changed. It
/// stays null when no comparison ran (DB_HOST not set, PostgreSQL unreachable). It lives here, not with the move, so the system
/// page does not depend on the move being present.
/// </summary>
public sealed class ImportComparisonState
{
    private readonly Lock _gate = new();
    private bool? _postgresUnchanged;

    public bool? PostgresUnchanged
    {
        get { lock (_gate) return _postgresUnchanged; }
        set { lock (_gate) _postgresUnchanged = value; }
    }
}
