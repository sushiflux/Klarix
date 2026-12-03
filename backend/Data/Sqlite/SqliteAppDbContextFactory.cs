using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Klarix.Api.Data.Sqlite;

/// <summary>
/// Design-time factory for "dotnet-ef migrations add --context SqliteAppDbContext ...". It points at a throwaway file in the
/// temp folder; adding a migration never opens it, and nothing of the developer's data is touched.
/// </summary>
public class SqliteAppDbContextFactory : IDesignTimeDbContextFactory<SqliteAppDbContext>
{
    public SqliteAppDbContext CreateDbContext(string[] args)
    {
        var file = Path.Combine(Path.GetTempPath(), "klarix-design-time.db");
        var options = new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(SqliteConnections.Runtime(file), SqliteConnections.ConfigureProvider)
            .Options;
        return new SqliteAppDbContext(options);
    }
}
