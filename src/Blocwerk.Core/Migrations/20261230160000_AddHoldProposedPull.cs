// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>The pull direction the model suggests for a hold. It only adds: the version before runs on it, and suggestions can be made again.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261230160000_AddHoldProposedPull")]
public sealed class AddHoldProposedPull : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>("ProposedPullCertainty", "Holds", type: "double precision", nullable: true);
        migrationBuilder.AddColumn<double>("ProposedPullDx", "Holds", type: "double precision", nullable: true);
        migrationBuilder.AddColumn<double>("ProposedPullDy", "Holds", type: "double precision", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("ProposedPullCertainty", "Holds");
        migrationBuilder.DropColumn("ProposedPullDx", "Holds");
        migrationBuilder.DropColumn("ProposedPullDy", "Holds");
    }
}
