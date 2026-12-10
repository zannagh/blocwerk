using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldSqueezeAxis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "SqueezeDx",
                table: "Holds",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "SqueezeDy",
                table: "Holds",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SqueezeDx",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "SqueezeDy",
                table: "Holds");
        }
    }
}
