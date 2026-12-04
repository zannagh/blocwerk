using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class StageScanViewMesh : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WallScanMeshes_GeometryModelId",
                table: "WallScanMeshes");

            migrationBuilder.AddColumn<Guid>(
                name: "UpdateSessionId",
                table: "WallScanMeshes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WallScanMeshes_GeometryModelId",
                table: "WallScanMeshes",
                column: "GeometryModelId",
                unique: true,
                filter: "\"UpdateSessionId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WallScanMeshes_UpdateSessionId",
                table: "WallScanMeshes",
                column: "UpdateSessionId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_WallScanMeshes_WallUpdateSessions_UpdateSessionId",
                table: "WallScanMeshes",
                column: "UpdateSessionId",
                principalTable: "WallUpdateSessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WallScanMeshes_WallUpdateSessions_UpdateSessionId",
                table: "WallScanMeshes");

            migrationBuilder.DropIndex(
                name: "IX_WallScanMeshes_GeometryModelId",
                table: "WallScanMeshes");

            migrationBuilder.DropIndex(
                name: "IX_WallScanMeshes_UpdateSessionId",
                table: "WallScanMeshes");

            migrationBuilder.DropColumn(
                name: "UpdateSessionId",
                table: "WallScanMeshes");

            migrationBuilder.CreateIndex(
                name: "IX_WallScanMeshes_GeometryModelId",
                table: "WallScanMeshes",
                column: "GeometryModelId",
                unique: true);
        }
    }
}
