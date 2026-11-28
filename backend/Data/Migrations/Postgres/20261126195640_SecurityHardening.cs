using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SecurityHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NormalizedUsername",
                table: "Users",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SessionVersion",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "TwoFactorLastTimeStep",
                table: "Users",
                type: "bigint",
                nullable: true);

            // Fill the new column for existing accounts before the unique index is created.
            // Usernames that differ only in case (possible until now) cannot share one normalized
            // value: the oldest account keeps it, later ones get "#<Id>" appended. They still sign
            // in with their exact username, which is matched first (AuthService).
            migrationBuilder.Sql("UPDATE \"Users\" SET \"NormalizedUsername\" = UPPER(TRIM(\"Username\"));");
            migrationBuilder.Sql(
                "UPDATE \"Users\" u SET \"NormalizedUsername\" = u.\"NormalizedUsername\" || '#' || u.\"Id\" " +
                "WHERE EXISTS (SELECT 1 FROM \"Users\" o WHERE o.\"NormalizedUsername\" = u.\"NormalizedUsername\" AND o.\"Id\" < u.\"Id\");");

            migrationBuilder.CreateIndex(
                name: "IX_Users_NormalizedUsername",
                table: "Users",
                column: "NormalizedUsername",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_NormalizedUsername",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "NormalizedUsername",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SessionVersion",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TwoFactorLastTimeStep",
                table: "Users");
        }
    }
}
