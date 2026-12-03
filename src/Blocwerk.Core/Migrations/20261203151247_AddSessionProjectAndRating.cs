using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionProjectAndRating : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "KeptAt",
                table: "ClimbingSessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectBoulderId",
                table: "ClimbingSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SessionRating",
                table: "Activities",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClimbingSessions_ProjectBoulderId",
                table: "ClimbingSessions",
                column: "ProjectBoulderId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Activities_SessionRating",
                table: "Activities",
                sql: "\"SessionRating\" BETWEEN 1 AND 5");

            migrationBuilder.AddForeignKey(
                name: "FK_ClimbingSessions_Boulders_ProjectBoulderId",
                table: "ClimbingSessions",
                column: "ProjectBoulderId",
                principalTable: "Boulders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClimbingSessions_Boulders_ProjectBoulderId",
                table: "ClimbingSessions");

            migrationBuilder.DropIndex(
                name: "IX_ClimbingSessions_ProjectBoulderId",
                table: "ClimbingSessions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Activities_SessionRating",
                table: "Activities");

            migrationBuilder.DropColumn(
                name: "KeptAt",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "ProjectBoulderId",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "SessionRating",
                table: "Activities");
        }
    }
}
