using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddRecurringTransactionEndDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EndDate",
                table: "RecurringTransactions",
                type: "timestamp without time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EndDate",
                table: "RecurringTransactions");
        }
    }
}
