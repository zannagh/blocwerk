// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>When a wall's admins were told that the server's own runner works on its photos. Null for every wall: nobody was told yet.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223040000_AddWallDeploymentRunnerNotice")]
public sealed class AddWallDeploymentRunnerNotice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTimeOffset>("DeploymentRunnerNoticeAt", "Walls", type: "timestamp with time zone", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("DeploymentRunnerNoticeAt", "Walls");
}
