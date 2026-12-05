using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Itzyolotl.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAcceptOrdersWhenClosed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AcceptOrdersWhenClosed",
                table: "StoreSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.UpdateData(
                table: "StoreSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "AcceptOrdersWhenClosed",
                value: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AcceptOrdersWhenClosed",
                table: "StoreSettings");
        }
    }
}
