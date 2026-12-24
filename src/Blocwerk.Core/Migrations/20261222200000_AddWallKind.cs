// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Whether a wall row is a wall or a section of a gym; every wall there is stays one. A section has a gym.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222200000_AddWallKind")]
public sealed class AddWallKind : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("Kind", "Walls", type: "integer", nullable: false, defaultValue: 0);
        migrationBuilder.AddCheckConstraint("CK_Walls_SectionHasGym", "Walls", "\"Kind\" = 0 OR \"GymId\" IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_Walls_SectionHasGym", "Walls");
        migrationBuilder.DropColumn("Kind", "Walls");
    }
}
