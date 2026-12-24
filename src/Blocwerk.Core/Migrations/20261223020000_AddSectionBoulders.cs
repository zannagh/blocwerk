// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>What a boulder in a gym's section has instead of marked holds: their colour and the day it was set. And who took it down, if somebody did.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223020000_AddSectionBoulders")]
public sealed class AddSectionBoulders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("HoldColor", "Boulders", type: "character varying(32)", maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<DateOnly>("SetOn", "Boulders", type: "date", nullable: true);
        migrationBuilder.AddColumn<int>("TakenDown", "Boulders", type: "integer", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("TakenDown", "Boulders");
        migrationBuilder.DropColumn("SetOn", "Boulders");
        migrationBuilder.DropColumn("HoldColor", "Boulders");
    }
}
