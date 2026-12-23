// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>The number of the last saved state of a hangboard or pull-up session. Only adds; sessions from before have 0.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261224160000_AddTrainingRevision")]
public sealed class AddTrainingRevision : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "Revision", table: "HangboardSessions", type: "integer", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<int>(name: "Revision", table: "PullupSessions", type: "integer", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "Revision", table: "HangboardSessions");
        migrationBuilder.DropColumn(name: "Revision", table: "PullupSessions");
    }
}
