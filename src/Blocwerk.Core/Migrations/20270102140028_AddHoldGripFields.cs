using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldGripFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ForHand",
                table: "Holds",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "TurnDeg",
                table: "Holds",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TurnFrameId",
                table: "Holds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UseWallArrow",
                table: "Holds",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ForHand",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "TurnDeg",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "TurnFrameId",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "UseWallArrow",
                table: "Holds");
        }
    }
}
