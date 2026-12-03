using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data.Sqlite;

// The one production context: the model of AppDbContext on the SQLite file <DATA_PATH>/klarix.db. Its migration history
// (Data/Migrations/Sqlite) starts with InitialCreate; every later model change gets a migration for this context only.
public class SqliteAppDbContext(DbContextOptions<SqliteAppDbContext> options) : AppDbContext(options);
