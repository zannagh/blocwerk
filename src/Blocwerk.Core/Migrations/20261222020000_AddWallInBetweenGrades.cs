// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>The wall's switch for in-between grades, off for every wall.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222020000_AddWallInBetweenGrades")]
public sealed class AddWallInBetweenGrades : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<bool>("AllowInBetweenGrades", "Walls", type: "boolean", nullable: false, defaultValue: false);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("AllowInBetweenGrades", "Walls");
}
