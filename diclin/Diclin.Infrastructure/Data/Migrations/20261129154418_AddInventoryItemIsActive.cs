using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Diclin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryItemIsActive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "InventoryItems",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "InventoryItems");
        }
    }
}
