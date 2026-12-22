// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222010000_AddWallVisitorsSeeLeaderboard")]
public sealed class AddWallVisitorsSeeLeaderboard : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<bool>("VisitorsSeeLeaderboard", "Walls", type: "boolean", nullable: false, defaultValue: false);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("VisitorsSeeLeaderboard", "Walls");
}
