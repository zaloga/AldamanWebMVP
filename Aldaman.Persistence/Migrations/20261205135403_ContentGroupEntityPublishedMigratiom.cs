using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aldaman.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ContentGroupEntityPublishedMigratiom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPublished",
                table: "ContentGroups",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "PublishedAtUtc",
                table: "ContentGroups",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContentGroups_IsPublished",
                table: "ContentGroups",
                column: "IsPublished");

            migrationBuilder.CreateIndex(
                name: "IX_ContentGroups_PublishedAtUtc",
                table: "ContentGroups",
                column: "PublishedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ContentGroups_IsPublished",
                table: "ContentGroups");

            migrationBuilder.DropIndex(
                name: "IX_ContentGroups_PublishedAtUtc",
                table: "ContentGroups");

            migrationBuilder.DropColumn(
                name: "IsPublished",
                table: "ContentGroups");

            migrationBuilder.DropColumn(
                name: "PublishedAtUtc",
                table: "ContentGroups");
        }
    }
}
