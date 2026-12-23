// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Recovery codes for two-factor, and what last happened to an account's second factor. Only adds; nobody has codes yet.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223060000_AddRecoveryCodes")]
public sealed class AddRecoveryCodes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("SecondFactorEvent", "Users", type: "integer", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>("SecondFactorEventAt", "Users", type: "timestamp with time zone", nullable: true);
        migrationBuilder.CreateTable(
            name: "RecoveryCodes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecoveryCodes", c => c.Id);
                table.ForeignKey("FK_RecoveryCodes_Users_UserId", c => c.UserId, "Users", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_RecoveryCodes_UserId_CodeHash", "RecoveryCodes", ["UserId", "CodeHash"], unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("RecoveryCodes");
        migrationBuilder.DropColumn("SecondFactorEventAt", "Users");
        migrationBuilder.DropColumn("SecondFactorEvent", "Users");
    }
}
