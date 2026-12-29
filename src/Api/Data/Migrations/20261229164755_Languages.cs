using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Languages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "language",
                table: "rooms",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Tamil");

            migrationBuilder.AddColumn<string>(
                name: "language",
                table: "queued_movies",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Tamil");

            migrationBuilder.AddColumn<string>(
                name: "language",
                table: "movies",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Tamil");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "language",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "language",
                table: "queued_movies");

            migrationBuilder.DropColumn(
                name: "language",
                table: "movies");
        }
    }
}
