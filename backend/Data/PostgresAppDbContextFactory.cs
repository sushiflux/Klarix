using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Klarix.Api.Data;

/// <summary>Design-time factory for "dotnet ef migrations add --context PostgresAppDbContext ...".</summary>
public class PostgresAppDbContextFactory : IDesignTimeDbContextFactory<PostgresAppDbContext>
{
    public PostgresAppDbContext CreateDbContext(string[] args)
    {
        var basePath = Directory.GetCurrentDirectory();
        if (!File.Exists(Path.Combine(basePath, "appsettings.json")))
        {
            // Fallback for running from solution root
            basePath = Path.Combine(basePath, "backend");
        }

        var config = new ConfigurationBuilder()
            .SetBasePath(basePath)
            .AddJsonFile("appsettings.json")
            .Build();

        // Design time only (migrations): appsettings.json carries no credentials; this fallback has no password
        // and is never connected to when adding migrations.
        var connectionString = config.GetConnectionString("DefaultConnection") is { Length: > 0 } cs
            ? cs
            : $"Host=localhost;Port=5432;Database={PostgresConnection.LegacyDefaultDatabaseName};Username=design-time";

        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        var opts = new DbContextOptionsBuilder<PostgresAppDbContext>()
            .UseNpgsql(connectionString, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .Options;
        return new PostgresAppDbContext(opts);
    }
}
