// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>The yes to counting ratings from Apple Health in the effort statistics. Only adds; nobody has said it yet.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261223080000_AddHealthRatingsCountSince")]
public sealed class AddHealthRatingsCountSince : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTimeOffset>("HealthRatingsCountSince", "Users", type: "timestamp with time zone", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("HealthRatingsCountSince", "Users");
}
