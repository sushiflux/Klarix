using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Klarix.Api.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddSharedAccountTransactionCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
                name: "IX_SharedAccountTransactionCategories_CategoryId",
                table: "SharedAccountTransactionCategories",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_SharedAccountTransactionCategories_UserId",
                table: "SharedAccountTransactionCategories",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SharedAccountTransactionCategories");
        }
    }
}
