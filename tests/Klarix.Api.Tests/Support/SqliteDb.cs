using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Support;

// The production model on an in-memory SQLite database, for code that only needs plain relational
// behaviour (ownership checks, "What's new" bookkeeping). Anything PostgreSQL-specific (serializable
// transactions, jsonb, xmin) is NOT covered by this; those paths need the PostgreSQL test host.
public sealed class SqliteTestDbContext(DbContextOptions<SqliteTestDbContext> options) : AppDbContext(options);

public sealed class SqliteDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public SqliteDb()
    {
        _connection.Open();
        using var db = Create();
        db.Database.EnsureCreated();
    }

    public AppDbContext Create() => Create([]);

    public AppDbContext Create(params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors) =>
        new SqliteTestDbContext(new DbContextOptionsBuilder<SqliteTestDbContext>().UseSqlite(_connection).AddInterceptors(interceptors).Options);

    public IDbContextFactory<AppDbContext> Factory => new ContextFactory(this);

    // A factory whose contexts run the given interceptors (e.g. to act between a query and its use).
    public IDbContextFactory<AppDbContext> FactoryWith(params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors) =>
        new ContextFactory(this, interceptors);

    public ApplicationUser AddUser(string name, string role = "Benutzer")
    {
        using var db = Create();
        var user = new ApplicationUser
        {
            Username = name,
            NormalizedUsername = name.ToUpperInvariant(),
            DisplayName = name,
            Role = role,
            PasswordHash = "x",
        };
        db.Users.Add(user);
        db.SaveChanges();
        return user;
    }

    public T Add<T>(T entity) where T : class
    {
        using var db = Create();
        db.Add(entity);
        db.SaveChanges();
        return entity;
    }

    public void Dispose() => _connection.Dispose();

    private sealed class ContextFactory(SqliteDb owner, Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[]? interceptors = null) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => owner.Create(interceptors ?? []);
    }
}
