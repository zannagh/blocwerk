using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddWallDemoSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DemoDayShift",
                table: "Walls",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DemoSourceWallId",
                table: "Walls",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ScanMeshModelId",
                table: "WallGeometryModels",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DemoDayShift",
                table: "Walls");

            migrationBuilder.DropColumn(
                name: "DemoSourceWallId",
                table: "Walls");

            migrationBuilder.DropColumn(
                name: "ScanMeshModelId",
                table: "WallGeometryModels");
        }
    }
}
