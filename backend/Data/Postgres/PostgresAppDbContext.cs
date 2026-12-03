using Klarix.Api.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Klarix.Api.Data;

// The context of the frozen PostgreSQL migration history (Data/Migrations/Postgres). Since the move to SQLite it is used only
// for the one-time move of an existing PostgreSQL database: the PostgreSQL migrations that are still due run on it first, then
// the data is copied into klarix.db. The namespace stays Klarix.Api.Data on purpose: the migrations of that history refer to
// this type by name.
public class PostgresAppDbContext(DbContextOptions<PostgresAppDbContext> options) : AppDbContext(options)
{
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // New migrations are added for SqliteAppDbContext only. Without this, MigrateAsync on this context would throw after the
        // first later model change ("pending model changes"), and the move from PostgreSQL could no longer run.
        optionsBuilder.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // jsonb on PostgreSQL; the SQLite context keeps the default TEXT mapping for both columns.
        b.Entity<ApplicationUser>().Property(u => u.DashboardLayoutJson).HasColumnType("jsonb");
        b.Entity<ApplicationUser>().Property(u => u.CountdownItemsJson).HasColumnType("jsonb");
    }
}
