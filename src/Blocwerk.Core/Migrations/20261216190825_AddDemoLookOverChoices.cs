using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddDemoLookOverChoices : Migration
    {
        /// <summary>
        /// Before the one-demo-per-wall index: of the demos made from one wall, the oldest (by creation, then id) stays
        /// that wall's demo; every other one is detached from it and loses its share token, so nobody reads it any more.
        /// The same SQL runs on PostgreSQL and SQLite.
        /// </summary>
        public const string DetachDuplicateDemosSql = """
            UPDATE "Walls" SET "DemoSourceWallId" = NULL, "ShareToken" = NULL
            WHERE "IsDemo" AND "DemoSourceWallId" IS NOT NULL AND EXISTS (
                SELECT 1 FROM "Walls" AS "Older"
                WHERE "Older"."IsDemo" AND "Older"."DemoSourceWallId" = "Walls"."DemoSourceWallId"
                  AND ("Older"."CreatedAt" < "Walls"."CreatedAt"
                       OR ("Older"."CreatedAt" = "Walls"."CreatedAt" AND "Older"."Id" < "Walls"."Id")));
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DemoLookOverChoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DemoWallId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Original = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Replacement = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Photo = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemoLookOverChoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DemoLookOverChoices_Walls_DemoWallId",
                        column: x => x.DemoWallId,
                        principalTable: "Walls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DemoLookOverChoices_DemoWallId_Kind_Original",
                table: "DemoLookOverChoices",
                columns: new[] { "DemoWallId", "Kind", "Original" },
                unique: true);

            migrationBuilder.Sql(DetachDuplicateDemosSql);
            migrationBuilder.CreateIndex(
                name: "IX_Walls_DemoSourceWallId",
                table: "Walls",
                column: "DemoSourceWallId",
                unique: true,
                filter: "\"DemoSourceWallId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Walls_DemoSourceWallId",
                table: "Walls");

            migrationBuilder.DropTable(
                name: "DemoLookOverChoices");
        }
    }
}
