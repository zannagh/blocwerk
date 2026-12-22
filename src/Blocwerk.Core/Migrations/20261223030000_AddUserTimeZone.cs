// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>The time zone a person's device reports. Null, as for everybody at first, keeps their days in UTC.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223030000_AddUserTimeZone")]
public sealed class AddUserTimeZone : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("TimeZoneId", "Users", type: "character varying(64)", maxLength: 64, nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("TimeZoneId", "Users");
}
