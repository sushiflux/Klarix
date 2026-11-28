using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SplitMultiAccountConnections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rückbau auf "eine BankConnection pro Konto" (siehe Session-Historie: der bisherige
            // Discovery-Flow, bei dem eine Bankverbindung mehrere Konten bedienen konnte, hing am
            // kaputten HIUPD-Segment-Parsing von libfintx und wurde durch direkte IBAN-Eingabe pro
            // Konto ersetzt). Für jede bestehende BankConnection mit MEHR ALS EINEM
            // BankConnectionAccount: alle bis auf den ersten (per Id sortiert) bekommen eine eigene,
            // neue BankConnection-Zeile mit identisch kopierten Zugangsdaten/BLZ/URL/Name/Bic.
            //
            // Korrelations-Pattern (wie schon in der RemoveSharedAccounts-Migration dieser Session):
            // eine temporäre Spalte MigratedFromBcaId auf BankConnections trägt die Id des
            // BankConnectionAccount, für den die neue Verbindung erzeugt wurde — robuster als sich
            // auf die Zeilenreihenfolge von INSERT...SELECT...RETURNING zu verlassen. Die Spalte wird
            // am Ende dieser Migration wieder gedroppt, sie existiert nur innerhalb dieses Schritts.
            migrationBuilder.AddColumn<int>(
                name: "MigratedFromBcaId",
                table: "BankConnections",
                type: "integer",
                nullable: true);

            migrationBuilder.Sql(@"
                WITH extra_accounts AS (
                    SELECT
                        bca.""Id"" AS ""BcaId"",
                        bca.""BankConnectionId"" AS ""SourceConnectionId"",
                        ROW_NUMBER() OVER (PARTITION BY bca.""BankConnectionId"" ORDER BY bca.""Id"") AS ""Rn""
                    FROM ""BankConnectionAccounts"" bca
                )
                INSERT INTO ""BankConnections"" (""UserId"", ""BankName"", ""BlzCode"", ""FinTsUrl"", ""EncryptedUsername"", ""EncryptedPin"", ""CreatedAt"", ""Bic"", ""MigratedFromBcaId"")
                SELECT src.""UserId"", src.""BankName"", src.""BlzCode"", src.""FinTsUrl"", src.""EncryptedUsername"", src.""EncryptedPin"", src.""CreatedAt"", src.""Bic"", ea.""BcaId""
                FROM extra_accounts ea
                JOIN ""BankConnections"" src ON src.""Id"" = ea.""SourceConnectionId""
                WHERE ea.""Rn"" > 1;
            ");

            migrationBuilder.Sql(@"
                UPDATE ""BankConnectionAccounts"" bca
                SET ""BankConnectionId"" = newconn.""Id""
                FROM ""BankConnections"" newconn
                WHERE newconn.""MigratedFromBcaId"" = bca.""Id"";
            ");

            migrationBuilder.DropColumn(
                name: "MigratedFromBcaId",
                table: "BankConnections");

            migrationBuilder.DropColumn(
                name: "LastDiscoveredAccountCount",
                table: "BankConnections");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LastDiscoveredAccountCount",
                table: "BankConnections",
                type: "integer",
                nullable: true);
        }
    }
}
