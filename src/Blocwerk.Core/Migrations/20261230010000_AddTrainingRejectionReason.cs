// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>Why a training version was turned down. Only adds; versions from before have none.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261230010000_AddTrainingRejectionReason")]
public sealed class AddTrainingRejectionReason : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "RejectionReason", table: "TrainingBundles", type: "integer", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "RejectionReason", table: "TrainingBundles");
    }
}
