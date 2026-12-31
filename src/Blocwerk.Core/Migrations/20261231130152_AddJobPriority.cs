using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddJobPriority : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RecognitionJobs_Status_Lane_CreatedAt",
                table: "RecognitionJobs");

            migrationBuilder.DropIndex(
                name: "IX_GpuJobs_Status_CreatedAt",
                table: "GpuJobs");

            migrationBuilder.AddColumn<int>(
                name: "JobPriority",
                table: "Users",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SortAt",
                table: "RecognitionJobs",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SortAt",
                table: "GpuJobs",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.UpdateData(
                table: "Users",
                keyColumn: "Id",
                keyValue: new Guid("00000000-0000-4000-8000-000000000001"),
                column: "JobPriority",
                value: null);

            // Jobs already there keep the order they had: by age.
            migrationBuilder.Sql("""UPDATE "RecognitionJobs" SET "SortAt" = "CreatedAt";""");
            migrationBuilder.Sql("""UPDATE "GpuJobs" SET "SortAt" = "CreatedAt";""");

            migrationBuilder.CreateIndex(
                name: "IX_RecognitionJobs_Status_Lane_SortAt",
                table: "RecognitionJobs",
                columns: new[] { "Status", "Lane", "SortAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GpuJobs_Status_SortAt",
                table: "GpuJobs",
                columns: new[] { "Status", "SortAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RecognitionJobs_Status_Lane_SortAt",
                table: "RecognitionJobs");

            migrationBuilder.DropIndex(
                name: "IX_GpuJobs_Status_SortAt",
                table: "GpuJobs");

            migrationBuilder.DropColumn(
                name: "JobPriority",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SortAt",
                table: "RecognitionJobs");

            migrationBuilder.DropColumn(
                name: "SortAt",
                table: "GpuJobs");

            migrationBuilder.CreateIndex(
                name: "IX_RecognitionJobs_Status_Lane_CreatedAt",
                table: "RecognitionJobs",
                columns: new[] { "Status", "Lane", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_GpuJobs_Status_CreatedAt",
                table: "GpuJobs",
                columns: new[] { "Status", "CreatedAt" });
        }
    }
}
