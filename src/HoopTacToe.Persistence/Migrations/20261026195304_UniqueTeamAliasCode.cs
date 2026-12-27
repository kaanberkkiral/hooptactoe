using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HoopTacToe.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UniqueTeamAliasCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeamAliases_BbrefCode",
                table: "TeamAliases");

            migrationBuilder.CreateIndex(
                name: "IX_TeamAliases_BbrefCode",
                table: "TeamAliases",
                column: "BbrefCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TeamAliases_BbrefCode",
                table: "TeamAliases");

            migrationBuilder.CreateIndex(
                name: "IX_TeamAliases_BbrefCode",
                table: "TeamAliases",
                column: "BbrefCode");
        }
    }
}
