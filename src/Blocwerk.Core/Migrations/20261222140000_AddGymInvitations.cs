// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222140000_AddGymInvitations")]
public sealed class AddGymInvitations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymInvitations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                GymId = table.Column<Guid>(type: "uuid", nullable: false),
                Role = table.Column<int>(type: "integer", nullable: false),
                TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                InvitedById = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymInvitations", x => x.Id);
                table.ForeignKey("FK_GymInvitations_Gyms_GymId", x => x.GymId, "Gyms", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GymInvitations_Users_InvitedById", x => x.InvitedById, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_GymInvitations_GymId", "GymInvitations", "GymId");
        migrationBuilder.CreateIndex("IX_GymInvitations_InvitedById", "GymInvitations", "InvitedById");
        migrationBuilder.CreateIndex("IX_GymInvitations_TokenHash", "GymInvitations", "TokenHash", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("GymInvitations");
}
