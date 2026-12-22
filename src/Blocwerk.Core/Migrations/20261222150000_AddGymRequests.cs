// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222150000_AddGymRequests")]
public sealed class AddGymRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Address = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                Website = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Relation = table.Column<int>(type: "integer", nullable: false),
                Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                Answer = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                GymId = table.Column<Guid>(type: "uuid", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymRequests", x => x.Id);
                table.ForeignKey("FK_GymRequests_Gyms_GymId", x => x.GymId, "Gyms", "Id", onDelete: ReferentialAction.SetNull);
                table.ForeignKey("FK_GymRequests_Users_UserId", x => x.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_GymRequests_GymId", "GymRequests", "GymId");
        migrationBuilder.CreateIndex("IX_GymRequests_Status_CreatedAt", "GymRequests", ["Status", "CreatedAt"]);
        migrationBuilder.CreateIndex("IX_GymRequests_UserId_CreatedAt", "GymRequests", ["UserId", "CreatedAt"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("GymRequests");
}
