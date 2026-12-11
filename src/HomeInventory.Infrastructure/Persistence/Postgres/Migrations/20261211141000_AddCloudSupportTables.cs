using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HomeInventory.Infrastructure.Persistence.Postgres.Migrations;

/// <summary>
/// Tablas fuera del modelo de EF Core que el modo nube necesita: el índice de
/// búsqueda (equivale a FTS5 en la base local), las fotos cifradas (en la nube
/// no hay carpeta compartida entre la PC y el servidor) y los ajustes
/// compartidos del asistente (lista blanca, secretos cifrados y vinculación).
/// </summary>
[DbContext(typeof(PostgresAppDbContext))]
[Migration("20261211141000_AddCloudSupportTables")]
public partial class AddCloudSupportTables : Migration
{
    protected override void BuildTargetModel(ModelBuilder model_builder)
    {
        model_builder.HasAnnotation("ProductVersion", "10.0.0");
    }

    protected override void Up(MigrationBuilder migration_builder)
    {
        migration_builder.Sql("CREATE EXTENSION IF NOT EXISTS unaccent;");
        migration_builder.Sql("""
            CREATE TABLE IF NOT EXISTS items_search (
                item_id uuid NOT NULL,
                household_id uuid NOT NULL,
                name text NOT NULL,
                document tsvector NOT NULL,
                PRIMARY KEY (household_id, item_id)
            );
            """);
        migration_builder.Sql("CREATE INDEX IF NOT EXISTS ix_items_search_document ON items_search USING GIN (document);");
        migration_builder.Sql("""
            CREATE TABLE IF NOT EXISTS photo_blobs (
                id character varying(100) PRIMARY KEY,
                content bytea NOT NULL,
                created_at_utc timestamp with time zone NOT NULL DEFAULT now()
            );
            """);
        migration_builder.Sql("""
            CREATE TABLE IF NOT EXISTS app_settings (
                key character varying(100) PRIMARY KEY,
                value text NOT NULL,
                updated_at_utc timestamp with time zone NOT NULL DEFAULT now()
            );
            """);
    }

    protected override void Down(MigrationBuilder migration_builder)
    {
        migration_builder.Sql("DROP TABLE IF EXISTS app_settings;");
        migration_builder.Sql("DROP TABLE IF EXISTS photo_blobs;");
        migration_builder.Sql("DROP TABLE IF EXISTS items_search;");
    }
}
