// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// Whether a deleted hold was taken out of a boulder. Only adds; <see cref="FillBoulderLostHold"/> fills it in. The default
/// stays on the column, so a server from before writes boulders as it did.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261226150000_AddBoulderLostHold")]
public sealed class AddBoulderLostHold : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "LostHold", table: "Boulders", type: "boolean", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "LostHold", table: "Boulders");
    }
}
