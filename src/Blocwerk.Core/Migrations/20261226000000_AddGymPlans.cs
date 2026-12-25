// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// A gym's map (draft, published versions, pictures to trace) and a boulder's place on it. Only adds, and the new columns on
/// Boulders may be empty, so the version before keeps working on the migrated database.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261226000000_AddGymPlans")]
public sealed class AddGymPlans : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>("PlanX", "Boulders", type: "double precision", nullable: true);
        migrationBuilder.AddColumn<double>("PlanY", "Boulders", type: "double precision", nullable: true);
        CreatePlans(migrationBuilder);
        CreateVersions(migrationBuilder);
        CreatePictures(migrationBuilder);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("GymPlanPictures");
        migrationBuilder.DropTable("GymPlanVersions");
        migrationBuilder.DropTable("GymPlans");
        migrationBuilder.DropColumn("PlanX", "Boulders");
        migrationBuilder.DropColumn("PlanY", "Boulders");
    }

    private static void CreatePlans(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymPlans",
            columns: table => new
            {
                GymId = table.Column<Guid>(type: "uuid", nullable: false),
                Draft = table.Column<string>(type: "text", nullable: true),
                Revision = table.Column<int>(type: "integer", nullable: false),
                DraftById = table.Column<Guid>(type: "uuid", nullable: true),
                DraftAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                PublishedNumber = table.Column<int>(type: "integer", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymPlans", x => x.GymId);
                table.ForeignKey("FK_GymPlans_Gyms_GymId", x => x.GymId, "Gyms", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GymPlans_Users_DraftById", x => x.DraftById, "Users", "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_GymPlans_DraftById", "GymPlans", "DraftById");
    }

    private static void CreateVersions(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymPlanVersions",
            columns: table => new
            {
                GymId = table.Column<Guid>(type: "uuid", nullable: false),
                Number = table.Column<int>(type: "integer", nullable: false),
                Content = table.Column<string>(type: "text", nullable: false),
                Summary = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                PublishedById = table.Column<Guid>(type: "uuid", nullable: true),
                PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymPlanVersions", x => new { x.GymId, x.Number });
                table.ForeignKey("FK_GymPlanVersions_Gyms_GymId", x => x.GymId, "Gyms", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GymPlanVersions_Users_PublishedById", x => x.PublishedById, "Users", "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_GymPlanVersions_PublishedById", "GymPlanVersions", "PublishedById");
    }

    private static void CreatePictures(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymPlanPictures",
            columns: table => new
            {
                GymId = table.Column<Guid>(type: "uuid", nullable: false),
                FloorId = table.Column<Guid>(type: "uuid", nullable: false),
                Content = table.Column<byte[]>(type: "bytea", nullable: false),
                ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymPlanPictures", x => new { x.GymId, x.FloorId });
                table.ForeignKey("FK_GymPlanPictures_Gyms_GymId", x => x.GymId, "Gyms", "Id", onDelete: ReferentialAction.Cascade);
            });
    }
}
