// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// Wall Training switched off for one user, kept as a row. Only adds; every row from before stays on. An older version
/// reads each row as on: delete the rows with a SwitchedOffAt before going back to one (docs/wall-training.md).
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261230150000_AddTrainingSwitchedOff")]
public sealed class AddTrainingSwitchedOff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(name: "SwitchedOffAt", table: "TrainingAccesses", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "SwitchedOffByUserId", table: "TrainingAccesses", type: "uuid", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Without the column a row means on.
        migrationBuilder.Sql("""DELETE FROM "TrainingAccesses" WHERE "SwitchedOffAt" IS NOT NULL;""");
        migrationBuilder.DropColumn(name: "SwitchedOffAt", table: "TrainingAccesses");
        migrationBuilder.DropColumn(name: "SwitchedOffByUserId", table: "TrainingAccesses");
    }
}
