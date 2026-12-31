// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Requests for one more home wall. It only adds: the version before runs on it.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261230170000_AddWallRequests")]
public sealed class AddWallRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WallRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                AllowedWalls = table.Column<int>(type: "integer", nullable: true),
                DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                Answer = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WallRequests", x => x.Id);
                table.ForeignKey("FK_WallRequests_Users_UserId", x => x.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_WallRequests_Status_CreatedAt", "WallRequests", ["Status", "CreatedAt"]);
        migrationBuilder.CreateIndex("IX_WallRequests_UserId_CreatedAt", "WallRequests", ["UserId", "CreatedAt"]);
        migrationBuilder.CreateIndex("IX_WallRequests_UserId_Waiting", "WallRequests", "UserId", unique: true, filter: "\"Status\" = 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("WallRequests");
}
