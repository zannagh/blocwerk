// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261228140000_AddGymClaims")]
public sealed class AddGymClaims : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymClaims",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                GymId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Relation = table.Column<int>(type: "integer", nullable: false),
                Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                Answer = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymClaims", x => x.Id);
                table.ForeignKey("FK_GymClaims_Gyms_GymId", x => x.GymId, "Gyms", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GymClaims_Users_UserId", x => x.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_GymClaims_GymId", "GymClaims", "GymId");
        migrationBuilder.CreateIndex("IX_GymClaims_Status_CreatedAt", "GymClaims", ["Status", "CreatedAt"]);
        migrationBuilder.CreateIndex("IX_GymClaims_UserId_CreatedAt", "GymClaims", ["UserId", "CreatedAt"]);
        migrationBuilder.CreateIndex("IX_GymClaims_UserId_GymId", "GymClaims", ["UserId", "GymId"], unique: true, filter: "\"Status\" = 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("GymClaims");
}
