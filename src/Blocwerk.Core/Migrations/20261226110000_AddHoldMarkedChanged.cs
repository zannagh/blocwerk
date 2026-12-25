// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// Whether somebody marked a hold as changed. Only adds, and fills nothing in: the review flag of older holds does not say
/// who set it. The default stays on the column, so a server from before writes holds as it did.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261226110000_AddHoldMarkedChanged")]
public sealed class AddHoldMarkedChanged : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "MarkedChanged", table: "Holds", type: "boolean", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "MarkedChanged", table: "Holds");
    }
}
