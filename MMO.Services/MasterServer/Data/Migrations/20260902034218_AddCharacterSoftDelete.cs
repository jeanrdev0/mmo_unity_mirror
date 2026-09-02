using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MasterServer.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCharacterSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_characters_name_normalized",
                table: "characters");

            migrationBuilder.AddColumn<DateTime>(
                name: "deleted_at",
                table: "characters",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_characters_name_normalized",
                table: "characters",
                column: "name_normalized",
                unique: true,
                filter: "deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_characters_name_normalized",
                table: "characters");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "characters");

            migrationBuilder.CreateIndex(
                name: "IX_characters_name_normalized",
                table: "characters",
                column: "name_normalized",
                unique: true);
        }
    }
}
