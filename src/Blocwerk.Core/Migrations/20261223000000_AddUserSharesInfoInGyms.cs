// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Whether somebody shares their info in gyms. Nobody does at first, also not who shares it on public walls: they were not asked.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223000000_AddUserSharesInfoInGyms")]
public sealed class AddUserSharesInfoInGyms : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("SharesInfoInGyms", "Users", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>("SharedInfoInGymsBefore", "Users", type: "boolean", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("SharedInfoInGymsBefore", "Users");
        migrationBuilder.DropColumn("SharesInfoInGyms", "Users");
    }
}
