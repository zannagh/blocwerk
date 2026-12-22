// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// When a clip's file was freed of what the recording device wrote into it, and whether the members keep one that was not.
/// Of every clip there is now, neither is its file known to be clean nor has cleaning it been tried: so no date, and the
/// members keep it. New rows always bring their own value; the default is for the existing ones.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222195000_AddBetaVideoMetadataRemovedAt")]
public sealed class AddBetaVideoMetadataRemovedAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>("MetadataRemovedAt", "BetaVideos", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<bool>("MembersKeepUncleaned", "BetaVideos", type: "boolean", nullable: false, defaultValue: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("MembersKeepUncleaned", "BetaVideos");
        migrationBuilder.DropColumn("MetadataRemovedAt", "BetaVideos");
    }
}
