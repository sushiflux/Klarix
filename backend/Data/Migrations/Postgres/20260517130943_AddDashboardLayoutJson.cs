using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddDashboardLayoutJson : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DashboardLayoutJson",
                table: "Users",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DashboardLayoutJson",
                table: "Users");
        }
    }
}
