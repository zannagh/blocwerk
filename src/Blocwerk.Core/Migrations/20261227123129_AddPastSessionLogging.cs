// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddPastSessionLogging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LoggingOpenedAt",
                table: "ClimbingSessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClimbingSessions_UserId_LoggingOpen",
                table: "ClimbingSessions",
                column: "UserId",
                unique: true,
                filter: "\"LoggingOpenedAt\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ClimbingSessions_UserId_LoggingOpen",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "LoggingOpenedAt",
                table: "ClimbingSessions");
        }
    }
}
