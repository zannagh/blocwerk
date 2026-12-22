// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Circuits: a boulder's grades for two and more laps, and the finished laps of a log entry.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222010000_AddBoulderLapGrades")]
public sealed class AddBoulderLapGrades : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("LapGrades", "Boulders", type: "text", nullable: true);
        migrationBuilder.AddColumn<int>("Laps", "Attempts", type: "integer", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("LapGrades", "Boulders");
        migrationBuilder.DropColumn("Laps", "Attempts");
    }
}
