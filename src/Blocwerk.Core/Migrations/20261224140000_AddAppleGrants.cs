// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Apple's refresh tokens, kept to be withdrawn with their link. Only adds; links made before have none.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261224140000_AddAppleGrants")]
public sealed class AddAppleGrants : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AppleGrants",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                LinkId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                Protected = table.Column<string>(type: "text", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                OrphanedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                NextTryAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Attempts = table.Column<int>(type: "integer", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_AppleGrants", g => g.Id));
        migrationBuilder.CreateIndex("IX_AppleGrants_LinkId_ClientId", "AppleGrants", ["LinkId", "ClientId"], unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("AppleGrants");
}
