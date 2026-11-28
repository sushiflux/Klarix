using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Data;

public class PostgresAppDbContext(DbContextOptions<PostgresAppDbContext> options) : AppDbContext(options);
