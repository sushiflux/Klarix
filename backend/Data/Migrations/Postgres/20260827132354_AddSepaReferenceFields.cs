using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddSepaReferenceFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CreditorId",
                table: "Transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerReference",
                table: "Transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EndToEndReference",
                table: "Transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MandateReference",
                table: "Transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientBic",
                table: "Transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientIban",
                table: "Transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreditorId",
                table: "SharedAccountTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerReference",
                table: "SharedAccountTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EndToEndReference",
                table: "SharedAccountTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MandateReference",
                table: "SharedAccountTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientBic",
                table: "SharedAccountTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientIban",
                table: "SharedAccountTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreditorId",
                table: "RecurringTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerReference",
                table: "RecurringTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EndToEndReference",
                table: "RecurringTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MandateReference",
                table: "RecurringTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientBic",
                table: "RecurringTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecipientIban",
                table: "RecurringTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_EndToEndReference",
                table: "Transactions",
                column: "EndToEndReference");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_MandateReference",
                table: "Transactions",
                column: "MandateReference");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Transactions_EndToEndReference",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_MandateReference",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "CreditorId",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "CustomerReference",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "EndToEndReference",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "MandateReference",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "RecipientBic",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "RecipientIban",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "CreditorId",
                table: "SharedAccountTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerReference",
                table: "SharedAccountTransactions");

            migrationBuilder.DropColumn(
                name: "EndToEndReference",
                table: "SharedAccountTransactions");

            migrationBuilder.DropColumn(
                name: "MandateReference",
                table: "SharedAccountTransactions");

            migrationBuilder.DropColumn(
                name: "RecipientBic",
                table: "SharedAccountTransactions");

            migrationBuilder.DropColumn(
                name: "RecipientIban",
                table: "SharedAccountTransactions");

            migrationBuilder.DropColumn(
                name: "CreditorId",
                table: "RecurringTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerReference",
                table: "RecurringTransactions");

            migrationBuilder.DropColumn(
                name: "EndToEndReference",
                table: "RecurringTransactions");

            migrationBuilder.DropColumn(
                name: "MandateReference",
                table: "RecurringTransactions");

            migrationBuilder.DropColumn(
                name: "RecipientBic",
                table: "RecurringTransactions");

            migrationBuilder.DropColumn(
                name: "RecipientIban",
                table: "RecurringTransactions");
        }
    }
}
