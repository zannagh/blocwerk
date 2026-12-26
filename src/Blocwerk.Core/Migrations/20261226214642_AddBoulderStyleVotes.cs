// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddBoulderStyleVotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HiddenHoldTypes",
                table: "Boulders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "HiddenStyles",
                table: "Boulders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "BoulderStyleVotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BoulderId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Styles = table.Column<int>(type: "integer", nullable: false),
                    HoldTypes = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BoulderStyleVotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BoulderStyleVotes_Boulders_BoulderId",
                        column: x => x.BoulderId,
                        principalTable: "Boulders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BoulderStyleVotes_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BoulderStyleVotes_BoulderId_UserId",
                table: "BoulderStyleVotes",
                columns: new[] { "BoulderId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BoulderStyleVotes_UserId",
                table: "BoulderStyleVotes",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BoulderStyleVotes");

            migrationBuilder.DropColumn(
                name: "HiddenHoldTypes",
                table: "Boulders");

            migrationBuilder.DropColumn(
                name: "HiddenStyles",
                table: "Boulders");
        }
    }
}
