// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// Every section of a gym is in update mode and nobody holds it, so a version from before sections shows none of them as a
/// public wall. Going down leaves them so.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223050000_KeepSectionsInUpdateMode")]
public sealed class KeepSectionsInUpdateMode : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("UPDATE \"Walls\" SET \"UnderMaintenance\" = TRUE, \"MaintenanceByUserId\" = NULL WHERE \"Kind\" = 1");
        migrationBuilder.AddCheckConstraint("CK_Walls_SectionInUpdateMode", "Walls", "\"Kind\" = 0 OR (\"UnderMaintenance\" AND \"MaintenanceByUserId\" IS NULL)");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropCheckConstraint("CK_Walls_SectionInUpdateMode", "Walls");
}
