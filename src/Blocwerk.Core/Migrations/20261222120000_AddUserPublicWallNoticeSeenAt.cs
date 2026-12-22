// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222120000_AddUserPublicWallNoticeSeenAt")]
public sealed class AddUserPublicWallNoticeSeenAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>("PublicWallNoticeSeenAt", "Users", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>("PublicWallNoticeFirstSeenAt", "Users", type: "timestamp with time zone", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PublicWallNoticeFirstSeenAt", "Users");
        migrationBuilder.DropColumn("PublicWallNoticeSeenAt", "Users");
    }
}
