using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <summary>
    /// A look-over card about a link a wall update kept over a clashing one remembers the hold and the kind of the link it dropped,
    /// so answering "two holds" can link it again. Nullable, no data change.
    /// </summary>
    public partial class AddLookOverDroppedLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DroppedLinkHoldId",
                table: "WallLookOverFindings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DroppedLinkKind",
                table: "WallLookOverFindings",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DroppedLinkKind",
                table: "WallLookOverFindings");

            migrationBuilder.DropColumn(
                name: "DroppedLinkHoldId",
                table: "WallLookOverFindings");
        }
    }
}
