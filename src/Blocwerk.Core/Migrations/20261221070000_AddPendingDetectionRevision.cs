// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261221070000_AddPendingDetectionRevision")]
public sealed class AddPendingDetectionRevision : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<int>("PendingDetectionRevision", "WallPanels", type: "integer", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("PendingDetectionRevision", "WallPanels");
}
