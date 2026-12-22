// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>When a person last ended all their browser sessions. Null for everybody: nobody is signed out by the update.</summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222140000_AddUserSessionsEndedAt")]
public sealed class AddUserSessionsEndedAt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<DateTimeOffset>("SessionsEndedAt", "Users", type: "timestamp with time zone", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("SessionsEndedAt", "Users");
}
