// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Whether somebody reads their usual scale in gyms with grades of their own. Everybody starts with the gym's.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261230140000_AddUserUsualScaleInGyms")]
public sealed class AddUserUsualScaleInGyms : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("PrefersUsualScaleInGyms", "Users", type: "boolean", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PrefersUsualScaleInGyms", "Users");
    }
}
