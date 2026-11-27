using Microsoft.EntityFrameworkCore;

namespace Fluxo.Api.Data;

public class PostgresAppDbContext(DbContextOptions<PostgresAppDbContext> options) : AppDbContext(options);
