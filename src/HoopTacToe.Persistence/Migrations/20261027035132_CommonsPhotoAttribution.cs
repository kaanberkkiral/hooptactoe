using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HoopTacToe.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommonsPhotoAttribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "PhotoUrl",
                table: "Players",
                type: "varchar(512)",
                unicode: false,
                maxLength: 512,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(256)",
                oldUnicode: false,
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoAuthor",
                table: "Players",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoLicense",
                table: "Players",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoLicenseUrl",
                table: "Players",
                type: "varchar(256)",
                unicode: false,
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoSourceUrl",
                table: "Players",
                type: "varchar(512)",
                unicode: false,
                maxLength: 512,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PhotoAuthor",
                table: "Players");

            migrationBuilder.DropColumn(
                name: "PhotoLicense",
                table: "Players");

            migrationBuilder.DropColumn(
                name: "PhotoLicenseUrl",
                table: "Players");

            migrationBuilder.DropColumn(
                name: "PhotoSourceUrl",
                table: "Players");

            migrationBuilder.AlterColumn<string>(
                name: "PhotoUrl",
                table: "Players",
                type: "varchar(256)",
                unicode: false,
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(512)",
                oldUnicode: false,
                oldMaxLength: 512,
                oldNullable: true);
        }
    }
}
