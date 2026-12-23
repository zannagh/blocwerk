// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>When an earlier wall photo was removed, and the hashes of all removed ones. The update itself removes nothing.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261224120000_AddRemovedWallPhotos")]
public sealed class AddRemovedWallPhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>("PhotoRemovedAt", "WallPanels", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>("PhotoRemovedAt", "WallResets", type: "timestamp with time zone", nullable: true);
        migrationBuilder.CreateTable(
            name: "WallRemovedPhotos",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WallId = table.Column<Guid>(type: "uuid", nullable: false),
                PhotoSha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                RemovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                RemovedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WallRemovedPhotos", x => x.Id);
                table.ForeignKey("FK_WallRemovedPhotos_Walls_WallId", x => x.WallId, "Walls", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_WallRemovedPhotos_WallId_PhotoSha256", "WallRemovedPhotos", ["WallId", "PhotoSha256"], unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("WallRemovedPhotos");
        migrationBuilder.DropColumn("PhotoRemovedAt", "WallResets");
        migrationBuilder.DropColumn("PhotoRemovedAt", "WallPanels");
    }
}
