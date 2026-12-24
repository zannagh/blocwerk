// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Who is barred from a gym's sections, and whether a gym lets every climber add boulders (no gym does at first).</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222210000_AddGymBars")]
public sealed class AddGymBars : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("ClimbersAddBoulders", "Gyms", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.CreateTable(
            name: "GymBars",
            columns: table => new
            {
                GymId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                BarredById = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymBars", x => new { x.GymId, x.UserId });
                table.ForeignKey("FK_GymBars_Gyms_GymId", x => x.GymId, "Gyms", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GymBars_Users_UserId", x => x.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GymBars_Users_BarredById", x => x.BarredById, "Users", "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_GymBars_UserId", "GymBars", "UserId");
        migrationBuilder.CreateIndex("IX_GymBars_BarredById", "GymBars", "BarredById");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("GymBars");
        migrationBuilder.DropColumn("ClimbersAddBoulders", "Gyms");
    }
}
