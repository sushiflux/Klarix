using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddCountdownItemsJson : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CountdownDate",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CountdownNote",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CountdownTitle",
                table: "Users");

            migrationBuilder.AddColumn<string>(
                name: "CountdownItemsJson",
                table: "Users",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CountdownItemsJson",
                table: "Users");

            migrationBuilder.AddColumn<DateTime>(
                name: "CountdownDate",
                table: "Users",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CountdownNote",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CountdownTitle",
                table: "Users",
                type: "text",
                nullable: true);
        }
    }
}
