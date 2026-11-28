using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddRecurringTransactionSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceTransactionId",
                table: "RecurringTransactions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurringTransactions_SourceTransactionId",
                table: "RecurringTransactions",
                column: "SourceTransactionId");

            migrationBuilder.AddForeignKey(
                name: "FK_RecurringTransactions_Transactions_SourceTransactionId",
                table: "RecurringTransactions",
                column: "SourceTransactionId",
                principalTable: "Transactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RecurringTransactions_Transactions_SourceTransactionId",
                table: "RecurringTransactions");

            migrationBuilder.DropIndex(
                name: "IX_RecurringTransactions_SourceTransactionId",
                table: "RecurringTransactions");

            migrationBuilder.DropColumn(
                name: "SourceTransactionId",
                table: "RecurringTransactions");
        }
    }
}
