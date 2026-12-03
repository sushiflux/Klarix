using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Data.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Tests.Support;

// The production context (SqliteAppDbContext) on an in-memory SQLite database, created by the real migrations, so service
// tests run on the schema the app runs on and with the amount rounding of AppDbContext. Foreign keys are on, as in the app.
// For the whole app on a real file (WAL, pragmas, start sequence) use KlarixApp.
public sealed class SqliteDb : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:;Foreign Keys=True");

    public SqliteDb()
    {
        _connection.Open();
        using var db = Create();
        db.Database.Migrate();
    }

    public AppDbContext Create() => Create([]);

    public AppDbContext Create(params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors) =>
        new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(_connection, SqliteConnections.ConfigureProvider)
            .AddInterceptors(interceptors)
            .Options);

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
