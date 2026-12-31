// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>When and by whom a gym was deleted, and the points its disputed boulders counted then. It only adds: the version before runs on it.</summary>
public partial class AddGymRemoval : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(name: "RemovedAt", table: "Gyms", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "RemovedByUserId", table: "Gyms", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<List<int>>(name: "KeptPoints", table: "Boulders", type: "integer[]", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "KeptPoints", table: "Boulders");
        migrationBuilder.DropColumn(name: "RemovedAt", table: "Gyms");
        migrationBuilder.DropColumn(name: "RemovedByUserId", table: "Gyms");
    }
}
