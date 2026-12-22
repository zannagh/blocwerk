// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222170000_AddGymReports")]
public sealed class AddGymReports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<Guid>(
            name: "WallId", table: "ContentReports", type: "uuid", nullable: true, oldClrType: typeof(Guid), oldType: "uuid");
        migrationBuilder.AddColumn<Guid>(name: "GymId", table: "ContentReports", type: "uuid", nullable: true);
        migrationBuilder.CreateIndex("IX_ContentReports_GymId", "ContentReports", "GymId");
        migrationBuilder.AddForeignKey(
            "FK_ContentReports_Gyms_GymId", "ContentReports", "GymId", "Gyms", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The older version knows no report without a wall.
        migrationBuilder.Sql("DELETE FROM \"ContentReports\" WHERE \"WallId\" IS NULL;");
        migrationBuilder.DropForeignKey("FK_ContentReports_Gyms_GymId", "ContentReports");
        migrationBuilder.DropIndex("IX_ContentReports_GymId", "ContentReports");
        migrationBuilder.DropColumn("GymId", "ContentReports");
        migrationBuilder.AlterColumn<Guid>(
            name: "WallId", table: "ContentReports", type: "uuid", nullable: false, oldClrType: typeof(Guid), oldType: "uuid", oldNullable: true);
    }
}
