// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>A number for each bar from a gym's sections, and what kind of thing it was set for.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223010000_AddGymBarNumber")]
public sealed class AddGymBarNumber : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Every bar there is gets a number of its own; new ones bring theirs along.
        migrationBuilder.AddColumn<Guid>("Id", "GymBars", type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()");
        migrationBuilder.Sql("""ALTER TABLE "GymBars" ALTER COLUMN "Id" DROP DEFAULT;""");
        migrationBuilder.CreateIndex("IX_GymBars_Id", "GymBars", "Id", unique: true);
        migrationBuilder.AddColumn<int>("FromKind", "GymBars", type: "integer", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("FromKind", "GymBars");
        migrationBuilder.DropIndex("IX_GymBars_Id", "GymBars");
        migrationBuilder.DropColumn("Id", "GymBars");
    }
}
