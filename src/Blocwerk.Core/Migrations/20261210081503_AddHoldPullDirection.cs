using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldPullDirection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "PullDx",
                table: "Holds",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PullDy",
                table: "Holds",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PullDx",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "PullDy",
                table: "Holds");
        }
    }
}
