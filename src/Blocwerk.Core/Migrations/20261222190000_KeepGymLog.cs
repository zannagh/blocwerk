// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>A gym's log outlives the gym: the foreign key that deleted it along goes.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222190000_KeepGymLog")]
public sealed class KeepGymLog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.DropForeignKey("FK_GymLog_Gyms_GymId", "GymLog");

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM \"GymLog\" WHERE \"GymId\" NOT IN (SELECT \"Id\" FROM \"Gyms\");");
        migrationBuilder.AddForeignKey(
            "FK_GymLog_Gyms_GymId", "GymLog", "GymId", "Gyms", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
    }
}
