using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddView3DVisitScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ApiKeyId",
                table: "WallVisitLinks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BoulderId",
                table: "WallVisitLinks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RedeemBy",
                table: "WallVisitLinks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Scope",
                table: "WallVisitLinks",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_WallVisitLinks_Scope_ExpiresAt",
                table: "WallVisitLinks",
                columns: new[] { "Scope", "ExpiresAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WallVisitLinks_Scope_ExpiresAt",
                table: "WallVisitLinks");

            migrationBuilder.DropColumn(
                name: "ApiKeyId",
                table: "WallVisitLinks");

            migrationBuilder.DropColumn(
                name: "BoulderId",
                table: "WallVisitLinks");

            migrationBuilder.DropColumn(
                name: "RedeemBy",
                table: "WallVisitLinks");

            migrationBuilder.DropColumn(
                name: "Scope",
                table: "WallVisitLinks");
        }
    }
}
