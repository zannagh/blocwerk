// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261221070100_AddAttemptTimeIsWallClock")]
public sealed class AddAttemptTimeIsWallClock : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        // Older rows have no reliable time convention, so they retain the legacy display.
        migrationBuilder.AddColumn<bool>("TimeIsWallClock", "Attempts", type: "boolean", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("TimeIsWallClock", "Attempts");
}
