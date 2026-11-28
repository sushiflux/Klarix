using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SecurityWave7 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TwoFactorPendingSecret",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SessionVersion",
                table: "RefreshTokens",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LastErrorCode",
                table: "BankConnectionAccounts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            // A setup that was started but never confirmed kept its secret in TwoFactorSecret with
            // TwoFactorEnabled = false. It now lives in the pending column, so the confirm of such a
            // setup still works after the update and TwoFactorSecret only ever holds an active secret.
            migrationBuilder.Sql("UPDATE \"Users\" SET \"TwoFactorPendingSecret\" = \"TwoFactorSecret\", \"TwoFactorSecret\" = NULL WHERE \"TwoFactorEnabled\" = FALSE AND \"TwoFactorSecret\" IS NOT NULL;");

            // Existing sessions belong to the current session version of their user; without this
            // every refresh cookie of a user with SessionVersion > 0 would be refused after the update.
            migrationBuilder.Sql("UPDATE \"RefreshTokens\" t SET \"SessionVersion\" = u.\"SessionVersion\" FROM \"Users\" u WHERE u.\"Id\" = t.\"UserId\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TwoFactorPendingSecret",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SessionVersion",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "LastErrorCode",
                table: "BankConnectionAccounts");
        }
    }
}
