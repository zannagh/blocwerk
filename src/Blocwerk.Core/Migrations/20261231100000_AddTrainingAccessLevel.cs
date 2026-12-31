// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Who Wall Training is open to, as an administrator chose it: one row, none until somebody chooses. Only adds.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261231100000_AddTrainingAccessLevel")]
public sealed class AddTrainingAccessLevel : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "TrainingInstanceSettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                Access = table.Column<int>(type: "integer", nullable: false),
                SetByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                SetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_TrainingInstanceSettings", x => x.Id));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "TrainingInstanceSettings");
}
