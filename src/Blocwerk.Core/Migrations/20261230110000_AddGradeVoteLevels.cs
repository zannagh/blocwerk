using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddGradeVoteLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LevelId",
                table: "GradeVotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradeVotes_LevelId",
                table: "GradeVotes",
                column: "LevelId");

            migrationBuilder.AddForeignKey(
                name: "FK_GradeVotes_GymGradeLevels_LevelId",
                table: "GradeVotes",
                column: "LevelId",
                principalTable: "GymGradeLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GradeVotes_GymGradeLevels_LevelId",
                table: "GradeVotes");

            migrationBuilder.DropIndex(
                name: "IX_GradeVotes_LevelId",
                table: "GradeVotes");

            migrationBuilder.DropColumn(
                name: "LevelId",
                table: "GradeVotes");
        }
    }
}
