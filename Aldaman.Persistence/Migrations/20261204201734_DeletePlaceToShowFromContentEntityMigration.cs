using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aldaman.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeletePlaceToShowFromContentEntityMigration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Contents_Order",
                table: "Contents");

            migrationBuilder.DropIndex(
                name: "IX_Contents_PlaceToShow",
                table: "Contents");

            migrationBuilder.DropColumn(
                name: "Order",
                table: "Contents");

            migrationBuilder.DropColumn(
                name: "PlaceToShow",
                table: "Contents");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Order",
                table: "Contents",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PlaceToShow",
                table: "Contents",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Contents_Order",
                table: "Contents",
                column: "Order");

            migrationBuilder.CreateIndex(
                name: "IX_Contents_PlaceToShow",
                table: "Contents",
                column: "PlaceToShow");
        }
    }
}
