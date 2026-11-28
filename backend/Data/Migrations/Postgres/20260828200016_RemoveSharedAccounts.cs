using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class RemoveSharedAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Datenmigration: jedes bestehende SharedAccount wird zu einem normalen Account des
            // bisherigen Owners, jede SharedAccountTransaction zu einer normalen Transaction dieses
            // Owners. Andere Mitglieder verlieren den Zugriff ersatzlos (SharedAccountMembers wird
            // ohne Übernahme gedroppt) — bewusste Design-Entscheidung: zwei Nutzer, die "dasselbe"
            // Bankkonto sehen wollen, richten künftig unabhängig voneinander je ihr eigenes Account
            // mit denselben Bank-Zugangsdaten ein, kein Teilen-Mechanismus mehr nötig.
            //
            // MigratedSharedAccountId ist eine rein temporäre Korrelationsspalte (nur innerhalb
            // dieser Migration), die die alte SharedAccount.Id auf der neuen Account-Zeile
            // mitführt, damit der nachfolgende Transactions-Insert weiß, welches neue Account zu
            // welcher alten SharedAccountTransaction.SharedAccountId gehört — ohne
            // RETURNING/OUTPUT-Klausel-Gymnastik, die zwischen Postgres und SQL Server ohnehin
            // unterschiedlich aussähe. Wird am Ende dieser Migration wieder gedroppt.
            migrationBuilder.Sql(@"ALTER TABLE ""Accounts"" ADD COLUMN ""MigratedSharedAccountId"" integer NULL;");

            migrationBuilder.Sql(@"
                INSERT INTO ""Accounts"" (""UserId"", ""Name"", ""Type"", ""Color"", ""IsDefault"", ""CurrentBalance"", ""MigratedSharedAccountId"")
                SELECT sa.""OwnerId"", sa.""Name"", 0, sa.""Color"", false, sa.""CurrentBalance"", sa.""Id""
                FROM ""SharedAccounts"" sa;
            ");

            // CategoryId-Fallback-Kette: der private Pro-Owner-Override aus
            // SharedAccountTransactionCategories, falls vorhanden, sonst der globale
            // SharedAccountTransaction.CategoryId — exakt wie am migrierten Owner sichtbar, bevor
            // diese Migration lief (andere Mitglieder hatten ohnehin eigene, jetzt nicht mehr
            // übernommene Overrides, siehe oben).
            migrationBuilder.Sql(@"
                INSERT INTO ""Transactions""
                    (""UserId"", ""AccountId"", ""Amount"", ""Description"", ""Date"", ""CategoryId"", ""Type"", ""Notes"",
                     ""IsBankSynced"", ""IsPending"", ""RecipientIban"", ""RecipientBic"", ""MandateReference"", ""CreditorId"",
                     ""EndToEndReference"", ""CustomerReference"")
                SELECT a.""UserId"", a.""Id"", sat.""Amount"", sat.""Description"", sat.""Date"",
                       COALESCE(satc.""CategoryId"", sat.""CategoryId""), sat.""Type"", COALESCE(sat.""Notes"", ''),
                       sat.""IsBankSynced"", sat.""IsPending"", sat.""RecipientIban"", sat.""RecipientBic"",
                       sat.""MandateReference"", sat.""CreditorId"", sat.""EndToEndReference"", sat.""CustomerReference""
                FROM ""SharedAccountTransactions"" sat
                JOIN ""Accounts"" a ON a.""MigratedSharedAccountId"" = sat.""SharedAccountId""
                LEFT JOIN ""SharedAccountTransactionCategories"" satc
                    ON satc.""SharedAccountTransactionId"" = sat.""Id"" AND satc.""UserId"" = a.""UserId"";
            ");

            migrationBuilder.Sql(@"
                UPDATE ""BankConnectionAccounts"" bca
                SET ""AccountId"" = a.""Id"", ""SharedAccountId"" = NULL
                FROM ""Accounts"" a
                WHERE a.""MigratedSharedAccountId"" = bca.""SharedAccountId"";
            ");

            migrationBuilder.Sql(@"ALTER TABLE ""Accounts"" DROP COLUMN ""MigratedSharedAccountId"";");

            migrationBuilder.DropTable(
                name: "SharedAccountMembers");

            migrationBuilder.DropTable(
                name: "SharedAccountTransactionCategories");

            migrationBuilder.DropTable(
                name: "SharedAccountTransactions");

            migrationBuilder.DropTable(
                name: "SharedAccounts");

            migrationBuilder.DropColumn(
                name: "SharedAccountId",
                table: "BankConnectionAccounts");
        }

        /// <inheritdoc />
        // Stellt nur das leere Schema wieder her — die migrierten Accounts/Transactions bleiben
        // unangetastet (das ist gewollt: sie sind jetzt eigenständige, normale Konten), es gibt
        // aber keinen Weg, sie automatisch zurück zu SharedAccounts zu konvertieren, sobald einmal
        // migriert (welches Account ursprünglich ein SharedAccount war, ist nicht mehr unterscheidbar
        // von einem regulär angelegten Account). Ein echter Rollback der Daten wäre nur aus einem
        // Backup vor dieser Migration möglich.
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SharedAccountId",
                table: "BankConnectionAccounts",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SharedAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerId = table.Column<int>(type: "integer", nullable: false),
                    Color = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    CurrentBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SharedAccounts_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SharedAccountMembers",
                columns: table => new
                {
                    SharedAccountId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedAccountMembers", x => new { x.SharedAccountId, x.UserId });
                    table.ForeignKey(
                        name: "FK_SharedAccountMembers_SharedAccounts_SharedAccountId",
                        column: x => x.SharedAccountId,
                        principalTable: "SharedAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SharedAccountMembers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SharedAccountTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CategoryId = table.Column<int>(type: "integer", nullable: true),
                    SharedAccountId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    CreditorId = table.Column<string>(type: "text", nullable: true),
                    CustomerReference = table.Column<string>(type: "text", nullable: true),
                    Date = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    EndToEndReference = table.Column<string>(type: "text", nullable: true),
                    IsBankSynced = table.Column<bool>(type: "boolean", nullable: false),
                    IsPending = table.Column<bool>(type: "boolean", nullable: false),
                    MandateReference = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    RecipientBic = table.Column<string>(type: "text", nullable: true),
                    RecipientIban = table.Column<string>(type: "text", nullable: true),
                    Type = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedAccountTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SharedAccountTransactions_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SharedAccountTransactions_SharedAccounts_SharedAccountId",
                        column: x => x.SharedAccountId,
                        principalTable: "SharedAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SharedAccountTransactionCategories",
                columns: table => new
                {
                    SharedAccountTransactionId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CategoryId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedAccountTransactionCategories", x => new { x.SharedAccountTransactionId, x.UserId });
                    table.ForeignKey(
                        name: "FK_SharedAccountTransactionCategories_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SharedAccountTransactionCategories_SharedAccountTransaction~",
                        column: x => x.SharedAccountTransactionId,
                        principalTable: "SharedAccountTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SharedAccountTransactionCategories_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SharedAccountMembers_UserId",
                table: "SharedAccountMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SharedAccounts_OwnerId",
                table: "SharedAccounts",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_SharedAccountTransactionCategories_CategoryId",
                table: "SharedAccountTransactionCategories",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_SharedAccountTransactionCategories_UserId",
                table: "SharedAccountTransactionCategories",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SharedAccountTransactions_CategoryId",
                table: "SharedAccountTransactions",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_SharedAccountTransactions_SharedAccountId_Date",
                table: "SharedAccountTransactions",
                columns: new[] { "SharedAccountId", "Date" });
        }
    }
}
