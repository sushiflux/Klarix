using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddPendingAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "LastPendingAmount",
                table: "BankConnections",
                type: "numeric",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastPendingAmount",
                table: "BankConnections");
        }
    }
}
