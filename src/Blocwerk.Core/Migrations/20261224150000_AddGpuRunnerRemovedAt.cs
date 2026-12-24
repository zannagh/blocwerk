// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>The mark of a revoked 3D runner that was removed from the lists. Only adds; no runner is removed yet.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261224150000_AddGpuRunnerRemovedAt")]
public sealed class AddGpuRunnerRemovedAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTimeOffset>("RemovedAt", "GpuRunners", type: "timestamp with time zone", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("RemovedAt", "GpuRunners");
}
