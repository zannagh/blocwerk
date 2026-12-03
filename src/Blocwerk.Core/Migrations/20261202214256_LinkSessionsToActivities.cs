using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class LinkSessionsToActivities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ActivityId",
                table: "ClimbingSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AutoClosed",
                table: "ClimbingSessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TimeSource",
                table: "Activities",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TimedEnd",
                table: "Activities",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TimedStart",
                table: "Activities",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClimbingSessions_ActivityId",
                table: "ClimbingSessions",
                column: "ActivityId");

            migrationBuilder.AddForeignKey(
                name: "FK_ClimbingSessions_Activities_ActivityId",
                table: "ClimbingSessions",
                column: "ActivityId",
                principalTable: "Activities",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClimbingSessions_Activities_ActivityId",
                table: "ClimbingSessions");

            migrationBuilder.DropIndex(
                name: "IX_ClimbingSessions_ActivityId",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "ActivityId",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "AutoClosed",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "TimeSource",
                table: "Activities");

            migrationBuilder.DropColumn(
                name: "TimedEnd",
                table: "Activities");

            migrationBuilder.DropColumn(
                name: "TimedStart",
                table: "Activities");
        }
    }
}
