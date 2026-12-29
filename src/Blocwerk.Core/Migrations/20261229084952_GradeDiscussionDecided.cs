using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class GradeDiscussionDecided : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Decided",
                table: "GradeDiscussions",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // Rounds from before this was kept count as decided, so they never merge into a new one. New rows always set it.
            migrationBuilder.Sql("ALTER TABLE \"GradeDiscussions\" ALTER COLUMN \"Decided\" DROP DEFAULT;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Decided",
                table: "GradeDiscussions");
        }
    }
}
