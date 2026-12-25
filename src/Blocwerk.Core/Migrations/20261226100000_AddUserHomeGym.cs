// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// A gym as somebody's home. Only adds, and the new column may be empty, so the version before keeps working on the migrated
/// database; only its write of a home wall fails for somebody who has a gym as home by then.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261226100000_AddUserHomeGym")]
public sealed class AddUserHomeGym : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>("HomeGymId", "Users", type: "uuid", nullable: true);
        migrationBuilder.CreateIndex("IX_Users_HomeGymId", "Users", "HomeGymId");
        migrationBuilder.AddForeignKey(
            "FK_Users_Gyms_HomeGymId", "Users", "HomeGymId", "Gyms", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
        migrationBuilder.AddCheckConstraint("CK_Users_OneHome", "Users", "NOT (\"HomeWallId\" IS NOT NULL AND \"HomeGymId\" IS NOT NULL)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_Users_OneHome", "Users");
        migrationBuilder.DropForeignKey("FK_Users_Gyms_HomeGymId", "Users");
        migrationBuilder.DropIndex("IX_Users_HomeGymId", "Users");
        migrationBuilder.DropColumn("HomeGymId", "Users");
    }
}
