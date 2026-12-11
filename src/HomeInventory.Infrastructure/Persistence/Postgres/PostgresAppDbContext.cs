using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HomeInventory.Infrastructure.Persistence;

/// <summary>
/// Contexto para PostgreSQL (modo nube, T-15.03). Usa el mismo modelo que la
/// base local; existe como tipo propio para que EF Core tome las migraciones
/// de <c>Persistence/Postgres/Migrations</c> y no las de SQLite.
/// </summary>
public sealed class PostgresAppDbContext : AppDbContext
{
    public const string provider_name = "Npgsql.EntityFrameworkCore.PostgreSQL";

    public PostgresAppDbContext(
        DbContextOptions<PostgresAppDbContext> options,
        Guid household_id,
        Guid? current_user_id = null) : base(options, household_id, current_user_id)
    {
    }

    public static DbContextOptions<PostgresAppDbContext> BuildOptions(string connection_string) =>
        new DbContextOptionsBuilder<PostgresAppDbContext>()
            // Sin reintentos automáticos: el índice de búsqueda abre transacciones
            // propias y la estrategia de reintento de EF Core no las admite.
            .UseNpgsql(connection_string)
            .Options;
}

/// <summary>Fábrica para <c>dotnet ef migrations add ... --context PostgresAppDbContext</c>.</summary>
public sealed class PostgresAppDbContextFactory : IDesignTimeDbContextFactory<PostgresAppDbContext>
{
    public PostgresAppDbContext CreateDbContext(string[] args) =>
        new(PostgresAppDbContext.BuildOptions("Host=localhost;Database=design_time;Username=design;Password=design"), Guid.Empty);
}
