// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Whether somebody answered that others see nothing of them, on public walls and in gyms. Nobody did yet, so nothing changes for anybody.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223235000_AddUserHiddenFromOthers")]
public sealed class AddUserHiddenFromOthers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("HiddenOnPublicWalls", "Users", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>("HiddenInGyms", "Users", type: "boolean", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("HiddenInGyms", "Users");
        migrationBuilder.DropColumn("HiddenOnPublicWalls", "Users");
    }
}
