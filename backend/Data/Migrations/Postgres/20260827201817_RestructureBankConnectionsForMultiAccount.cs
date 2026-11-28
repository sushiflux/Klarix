using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class RestructureBankConnectionsForMultiAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Reihenfolge ist entscheidend: erst die neue Tabelle anlegen, DANN die Bestandsdaten
            // hinüberkopieren (INSERT...SELECT), und ERST DANACH die alten Spalten droppen — sonst
            // gehen Iban/Bic/AccountId/SharedAccountId/LastSync/... jeder bestehenden
            // BankConnection ersatzlos verloren, bevor sie je in BankConnectionAccounts landen.
            migrationBuilder.DropForeignKey(
                name: "FK_BankConnections_Accounts_AccountId",
                table: "BankConnections");

            migrationBuilder.DropIndex(
                name: "IX_BankConnections_AccountId",
                table: "BankConnections");

            migrationBuilder.CreateTable(
                name: "BankConnectionAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BankConnectionId = table.Column<int>(type: "integer", nullable: false),
                    AccountId = table.Column<int>(type: "integer", nullable: true),
                    SharedAccountId = table.Column<int>(type: "integer", nullable: true),
                    BankAccountNumber = table.Column<string>(type: "text", nullable: false),
                    Iban = table.Column<string>(type: "text", nullable: true),
                    Bic = table.Column<string>(type: "text", nullable: true),
                    SubAccount = table.Column<int>(type: "integer", nullable: true),
                    LastSync = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    SyncStatus = table.Column<int>(type: "integer", nullable: false),
                    LastError = table.Column<string>(type: "text", nullable: true),
                    LastBankBalance = table.Column<decimal>(type: "numeric", nullable: true),
                    LastPendingAmount = table.Column<decimal>(type: "numeric", nullable: true),
                    LastImportedCount = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankConnectionAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BankConnectionAccounts_Accounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_BankConnectionAccounts_BankConnections_BankConnectionId",
                        column: x => x.BankConnectionId,
                        principalTable: "BankConnections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BankConnectionAccounts_AccountId",
                table: "BankConnectionAccounts",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_BankConnectionAccounts_BankConnectionId",
                table: "BankConnectionAccounts",
                column: "BankConnectionId");

            // Bestandsdaten kopieren: pro BankConnection genau eine BankConnectionAccount-Zeile mit
            // den bisherigen Werten. BankAccountNumber bleibt leer (""), da die alte
            // ConnectionDetails.Account/-Nummer nicht separat gespeichert wurde — der erste Sync
            // nach diesem Update matcht stattdessen über Iban gegen die frisch abgerufene
            // Kontenliste (siehe BankSyncService.SyncAsync).
            migrationBuilder.Sql(@"
                INSERT INTO ""BankConnectionAccounts""
                    (""BankConnectionId"", ""AccountId"", ""SharedAccountId"", ""BankAccountNumber"",
                     ""Iban"", ""Bic"", ""LastSync"", ""SyncStatus"", ""LastError"",
                     ""LastBankBalance"", ""LastPendingAmount"", ""LastImportedCount"", ""IsActive"", ""CreatedAt"")
                SELECT
                    ""Id"", ""AccountId"", ""SharedAccountId"", '',
                    ""Iban"", ""Bic"", ""LastSync"", ""SyncStatus"", ""LastError"",
                    ""LastBankBalance"", ""LastPendingAmount"", ""LastImportedCount"", ""IsActive"", now()
                FROM ""BankConnections"";
            ");

            migrationBuilder.DropColumn(
                name: "AccountId",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "Bic",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "Iban",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "LastBankBalance",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "LastError",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "LastImportedCount",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "LastPendingAmount",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "LastSync",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "SharedAccountId",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "SyncStatus",
                table: "BankConnections");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BankConnectionAccounts");

            migrationBuilder.AddColumn<int>(
                name: "AccountId",
                table: "BankConnections",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Bic",
                table: "BankConnections",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Iban",
                table: "BankConnections",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "BankConnections",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "LastBankBalance",
                table: "BankConnections",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastError",
                table: "BankConnections",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastImportedCount",
                table: "BankConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "LastPendingAmount",
                table: "BankConnections",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastSync",
                table: "BankConnections",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SharedAccountId",
                table: "BankConnections",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SyncStatus",
                table: "BankConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_BankConnections_AccountId",
                table: "BankConnections",
                column: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_BankConnections_Accounts_AccountId",
                table: "BankConnections",
                column: "AccountId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
