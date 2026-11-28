using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data;

/// <summary>
/// Lets every service inject <c>IDbContextFactory&lt;AppDbContext&gt;</c> while the registered
/// context is the concrete <see cref="PostgresAppDbContext"/> (the migrations and their history
/// belong to that type; the tests use their own SQLite subclass of <see cref="AppDbContext"/>).
/// EF's own <c>IDbContextFactory&lt;TContext&gt;</c> is invariant in TContext, so a factory for a
/// derived type can't be substituted directly — this wrapper just delegates to it.
/// </summary>
public class DelegatingDbContextFactory<TContext>(IDbContextFactory<TContext> inner) : IDbContextFactory<AppDbContext>
    where TContext : AppDbContext
{
    public AppDbContext CreateDbContext() => inner.CreateDbContext();

    public async Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        await inner.CreateDbContextAsync(cancellationToken);
}
