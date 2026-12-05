using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aldaman.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ContentGroupPlacementEntityMigratiom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GroupOrder",
                table: "ContentGroups");

            migrationBuilder.DropColumn(
                name: "PlaceToShow",
                table: "ContentGroups");

            migrationBuilder.CreateTable(
                name: "ContentGroupPlacements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContentGroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlaceToShow = table.Column<int>(type: "int", nullable: false),
                    Order = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentGroupPlacements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContentGroupPlacements_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContentGroupPlacements_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContentGroupPlacements_ContentGroups_ContentGroupId",
                        column: x => x.ContentGroupId,
                        principalTable: "ContentGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContentGroupPlacements_ContentGroupId_PlaceToShow",
                table: "ContentGroupPlacements",
                columns: new[] { "ContentGroupId", "PlaceToShow" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContentGroupPlacements_CreatedByUserId",
                table: "ContentGroupPlacements",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ContentGroupPlacements_PlaceToShow_Order",
                table: "ContentGroupPlacements",
                columns: new[] { "PlaceToShow", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentGroupPlacements_UpdatedByUserId",
                table: "ContentGroupPlacements",
                column: "UpdatedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContentGroupPlacements");

            migrationBuilder.AddColumn<int>(
                name: "GroupOrder",
                table: "ContentGroups",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PlaceToShow",
                table: "ContentGroups",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }
    }
}
