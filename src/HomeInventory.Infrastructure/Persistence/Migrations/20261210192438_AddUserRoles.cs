using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeInventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "user_accounts",
                type: "TEXT",
                maxLength: 16,
                nullable: false,
                // Las cuentas anteriores a los roles administran el hogar: así nadie
                // pierde permisos al actualizar. Las nuevas se crean como Editor.
                defaultValue: "Administrator");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Role",
                table: "user_accounts");
        }
    }
}
