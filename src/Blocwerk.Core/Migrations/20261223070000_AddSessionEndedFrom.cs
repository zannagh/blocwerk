// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Where a session was ended, app or web. Only adds; older sessions stay unknown.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223070000_AddSessionEndedFrom")]
public sealed class AddSessionEndedFrom : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<int>("EndedFrom", "ClimbingSessions", type: "integer", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("EndedFrom", "ClimbingSessions");
}
