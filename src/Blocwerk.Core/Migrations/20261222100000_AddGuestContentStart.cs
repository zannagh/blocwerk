// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222100000_AddGuestContentStart")]
public sealed class AddGuestContentStart : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GuestContentStarts",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                CommentsFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_GuestContentStarts", x => x.Id));

        // Comments written until now were promised to stay with the members.
        migrationBuilder.Sql("""INSERT INTO "GuestContentStarts" ("Id", "CommentsFrom") VALUES (1, now());""");

        // Whoever shares now has been read under their real name.
        migrationBuilder.AddColumn<bool>(name: "SharedInfoBefore", table: "Users", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.Sql("""UPDATE "Users" SET "SharedInfoBefore" = true WHERE "SharesInfoOnPublicWalls";""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "SharedInfoBefore", table: "Users");
        migrationBuilder.DropTable("GuestContentStarts");
    }
}
