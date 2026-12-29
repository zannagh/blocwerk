// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddGymGradeLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "UsesGradeLevels",
                table: "Gyms",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "GradeIsExact",
                table: "Boulders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "GradeLevelId",
                table: "Boulders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GymGradeLevels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GymId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    From = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    To = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    CountsAs = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IsRetired = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymGradeLevels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GymGradeLevels_Gyms_GymId",
                        column: x => x.GymId,
                        principalTable: "Gyms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Boulders_GradeLevelId",
                table: "Boulders",
                column: "GradeLevelId");

            migrationBuilder.CreateIndex(
                name: "IX_GymGradeLevels_GymId_Position",
                table: "GymGradeLevels",
                columns: new[] { "GymId", "Position" });

            migrationBuilder.AddForeignKey(
                name: "FK_Boulders_GymGradeLevels_GradeLevelId",
                table: "Boulders",
                column: "GradeLevelId",
                principalTable: "GymGradeLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Boulders_GymGradeLevels_GradeLevelId",
                table: "Boulders");

            migrationBuilder.DropTable(
                name: "GymGradeLevels");

            migrationBuilder.DropIndex(
                name: "IX_Boulders_GradeLevelId",
                table: "Boulders");

            migrationBuilder.DropColumn(
                name: "UsesGradeLevels",
                table: "Gyms");

            migrationBuilder.DropColumn(
                name: "GradeIsExact",
                table: "Boulders");

            migrationBuilder.DropColumn(
                name: "GradeLevelId",
                table: "Boulders");
        }
    }
}
