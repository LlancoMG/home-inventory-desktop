using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HomeInventory.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261014140000_AddItemsSearchFts5")]
public partial class AddItemsSearchFts5 : Migration
{
    protected override void BuildTargetModel(ModelBuilder model_builder)
    {
        model_builder.HasAnnotation("ProductVersion", "10.0.0");
    }

    protected override void Up(MigrationBuilder migration_builder)
    {
        migration_builder.Sql("CREATE VIRTUAL TABLE IF NOT EXISTS items_search USING fts5(item_id UNINDEXED, household_id UNINDEXED, name, description, brand, tags, notes, location_path, tokenize='unicode61 remove_diacritics 2');");
    }

    protected override void Down(MigrationBuilder migration_builder)
    {
        migration_builder.Sql("DROP TABLE IF EXISTS items_search;");
    }
}
