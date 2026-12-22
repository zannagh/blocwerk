// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222000000_AddGuestContentStart")]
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
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("GuestContentStarts");
}
