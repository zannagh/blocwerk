// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// For "Needs your attention": who looked at a newly opened gym, and when (the gyms there already count as looked at), and an
/// index of the open votes against a grade. It only adds: the version before runs on it.
/// </summary>
public partial class AddGymLookedAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>("LookedAtAt", "Gyms", type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<Guid>("LookedAtById", "Gyms", type: "uuid", nullable: true);
        migrationBuilder.Sql("UPDATE \"Gyms\" SET \"LookedAtAt\" = now();");
        migrationBuilder.CreateIndex(
            "IX_GradeVotes_Disputing", "GradeVotes", "BoulderId", filter: "NOT \"Settled\" AND \"Against\" IS NOT NULL AND \"Grade\" <> \"Against\"");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_GradeVotes_Disputing", "GradeVotes");
        migrationBuilder.DropColumn("LookedAtAt", "Gyms");
        migrationBuilder.DropColumn("LookedAtById", "Gyms");
    }
}
