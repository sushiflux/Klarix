using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres;

/// <inheritdoc />
public partial class GoalDebtAccountAndDefaultListsMarker : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "DefaultListsSeededAt",
            table: "Users",
            type: "timestamp without time zone",
            nullable: true);

        // Every account that exists now already went through the old start-up seeding (it refilled an empty
        // list at every start), so the defaults count as given: nothing is seeded for them again and a list
        // that was emptied on purpose stays empty. Only accounts created afterwards start with null.
        migrationBuilder.Sql("""UPDATE "Users" SET "DefaultListsSeededAt" = (now() AT TIME ZONE 'utc') WHERE "DefaultListsSeededAt" IS NULL;""");

        migrationBuilder.AddColumn<int>(
            name: "AccountId",
            table: "Goals",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "AccountId",
            table: "Debts",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Goals_AccountId",
            table: "Goals",
            column: "AccountId");

        migrationBuilder.CreateIndex(
            name: "IX_Debts_AccountId",
            table: "Debts",
            column: "AccountId");

        migrationBuilder.AddForeignKey(
            name: "FK_Debts_Accounts_AccountId",
            table: "Debts",
            column: "AccountId",
            principalTable: "Accounts",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_Goals_Accounts_AccountId",
            table: "Goals",
            column: "AccountId",
            principalTable: "Accounts",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Debts_Accounts_AccountId",
            table: "Debts");

        migrationBuilder.DropForeignKey(
            name: "FK_Goals_Accounts_AccountId",
            table: "Goals");

        migrationBuilder.DropIndex(
            name: "IX_Goals_AccountId",
            table: "Goals");

        migrationBuilder.DropIndex(
            name: "IX_Debts_AccountId",
            table: "Debts");

        migrationBuilder.DropColumn(
            name: "DefaultListsSeededAt",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "AccountId",
            table: "Goals");

        migrationBuilder.DropColumn(
            name: "AccountId",
            table: "Debts");
    }
}
