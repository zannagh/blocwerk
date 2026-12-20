using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class SessionsByGrade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ClimbingSessions_WallOrGym",
                table: "ClimbingSessions");

            migrationBuilder.AddColumn<bool>(
                name: "WithoutGym",
                table: "GymAscents",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_GymAscents_WithoutGym",
                table: "GymAscents",
                sql: "NOT (\"WithoutGym\" AND \"GymId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ClimbingSessions_WallOrGym",
                table: "ClimbingSessions",
                sql: "NOT (\"WallId\" IS NOT NULL AND \"GymId\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_GymAscents_WithoutGym",
                table: "GymAscents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ClimbingSessions_WallOrGym",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "WithoutGym",
                table: "GymAscents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ClimbingSessions_WallOrGym",
                table: "ClimbingSessions",
                sql: "(\"WallId\" IS NULL) <> (\"GymId\" IS NULL)");
        }
    }
}
