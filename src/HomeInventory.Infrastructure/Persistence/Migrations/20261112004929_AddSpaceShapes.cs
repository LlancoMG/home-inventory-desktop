using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeInventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpaceShapes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ShapeKind",
                table: "spaces",
                type: "TEXT",
                maxLength: 16,
                nullable: false,
                defaultValue: "Rectangle");

            migrationBuilder.AddColumn<string>(
                name: "ShapePoints",
                table: "spaces",
                type: "TEXT",
                maxLength: 4000,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ShapeKind",
                table: "spaces");

            migrationBuilder.DropColumn(
                name: "ShapePoints",
                table: "spaces");
        }
    }
}
