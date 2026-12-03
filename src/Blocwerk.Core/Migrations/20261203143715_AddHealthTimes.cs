using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHealthTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HealthSyncSince",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HealthEnd",
                table: "Activities",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HealthStart",
                table: "Activities",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "Activities",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-4000-8000-000000000001"),
                column: "HealthSyncSince",
                value: null);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Activities_HealthTimes",
                table: "Activities",
                sql: "(\"HealthStart\" IS NULL) = (\"HealthEnd\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Activities_HealthTimes",
                table: "Activities");

            migrationBuilder.DropColumn(
                name: "HealthSyncSince",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "HealthEnd",
                table: "Activities");

            migrationBuilder.DropColumn(
                name: "HealthStart",
                table: "Activities");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Activities");
        }
    }
}
