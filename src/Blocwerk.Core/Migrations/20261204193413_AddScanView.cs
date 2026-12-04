using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddScanView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WallScanMeshes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GeometryModelId = table.Column<Guid>(type: "uuid", nullable: false),
                    TextureWidth = table.Column<int>(type: "integer", nullable: false),
                    TextureHeight = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WallScanMeshes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WallScanMeshes_WallGeometryModels_GeometryModelId",
                        column: x => x.GeometryModelId,
                        principalTable: "WallGeometryModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WallScanZooms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PanelId = table.Column<Guid>(type: "uuid", nullable: false),
                    PhotoSha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    GeometryModelId = table.Column<Guid>(type: "uuid", nullable: true),
                    Width = table.Column<int>(type: "integer", nullable: false),
                    Height = table.Column<int>(type: "integer", nullable: false),
                    TileSize = table.Column<int>(type: "integer", nullable: false),
                    FadeFrom = table.Column<double>(type: "double precision", nullable: false),
                    FadeTo = table.Column<double>(type: "double precision", nullable: false),
                    CameraJson = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WallScanZooms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WallScanZooms_WallGeometryModels_GeometryModelId",
                        column: x => x.GeometryModelId,
                        principalTable: "WallGeometryModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WallScanZooms_WallPanels_PanelId",
                        column: x => x.PanelId,
                        principalTable: "WallPanels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WallScanFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ZoomId = table.Column<Guid>(type: "uuid", nullable: true),
                    MeshId = table.Column<Guid>(type: "uuid", nullable: true),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    Col = table.Column<int>(type: "integer", nullable: false),
                    Row = table.Column<int>(type: "integer", nullable: false),
                    BoxJson = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    StoredPath = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WallScanFiles", x => x.Id);
                    table.CheckConstraint("CK_WallScanFiles_Owner", "(\"ZoomId\" IS NULL) <> (\"MeshId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_WallScanFiles_WallScanMeshes_MeshId",
                        column: x => x.MeshId,
                        principalTable: "WallScanMeshes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WallScanFiles_WallScanZooms_ZoomId",
                        column: x => x.ZoomId,
                        principalTable: "WallScanZooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WallScanFiles_MeshId",
                table: "WallScanFiles",
                column: "MeshId");

            migrationBuilder.CreateIndex(
                name: "IX_WallScanFiles_Sha256",
                table: "WallScanFiles",
                column: "Sha256");

            migrationBuilder.CreateIndex(
                name: "IX_WallScanFiles_ZoomId",
                table: "WallScanFiles",
                column: "ZoomId");

            migrationBuilder.CreateIndex(
                name: "IX_WallScanMeshes_GeometryModelId",
                table: "WallScanMeshes",
                column: "GeometryModelId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WallScanZooms_GeometryModelId",
                table: "WallScanZooms",
                column: "GeometryModelId");

            migrationBuilder.CreateIndex(
                name: "IX_WallScanZooms_PanelId_PhotoSha256",
                table: "WallScanZooms",
                columns: new[] { "PanelId", "PhotoSha256" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WallScanFiles");

            migrationBuilder.DropTable(
                name: "WallScanMeshes");

            migrationBuilder.DropTable(
                name: "WallScanZooms");
        }
    }
}
