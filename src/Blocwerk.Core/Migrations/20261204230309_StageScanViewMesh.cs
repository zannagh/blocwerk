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
                column: "GeometryModelId");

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
            // Back to one mesh per model: keep each model's live one (the newest of an applied, not undone update, or
            // one that came with no update), as ScanViewLiveMesh picks it; staged, replaced and undone versions go.
            migrationBuilder.Sql("""
                DELETE FROM "WallScanMeshes" WHERE "Id" NOT IN (
                    SELECT DISTINCT ON (k."GeometryModelId") k."Id"
                    FROM "WallScanMeshes" k
                    LEFT JOIN "WallUpdateSessions" s ON s."Id" = k."UpdateSessionId"
                    WHERE k."UpdateSessionId" IS NULL
                        OR (s."Status" = 1 AND NOT EXISTS (
                            SELECT 1 FROM "WallUpdateRecords" r WHERE r."SessionId" = k."UpdateSessionId" AND r."UndoneAt" IS NOT NULL))
                    ORDER BY k."GeometryModelId", COALESCE(s."ClosedAt", k."CreatedAt") DESC, k."CreatedAt" DESC, k."Id");
                """);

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
