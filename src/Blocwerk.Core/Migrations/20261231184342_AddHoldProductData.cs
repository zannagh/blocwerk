using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldProductData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Mount",
                table: "Holds",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SetMemberId",
                table: "Holds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedOnWallId",
                table: "HoldProducts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Mounts",
                table: "HoldProducts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Prices",
                table: "HoldProducts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SetMembers",
                table: "HoldProducts",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WallHoldProducts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WallId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Changed = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: true),
                    BuyUrl = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    Image = table.Column<byte[]>(type: "bytea", nullable: true),
                    ImageContentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ImageSha256 = table.Column<byte[]>(type: "bytea", nullable: true),
                    Mounts = table.Column<int>(type: "integer", nullable: false),
                    SetMembers = table.Column<string>(type: "text", nullable: true),
                    Prices = table.Column<string>(type: "text", nullable: true),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    InQueue = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WallHoldProducts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WallHoldProducts_HoldProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "HoldProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WallHoldProducts_Users_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WallHoldProducts_Walls_WallId",
                        column: x => x.WallId,
                        principalTable: "Walls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WallHoldProducts_ChangedByUserId",
                table: "WallHoldProducts",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_WallHoldProducts_ProductId",
                table: "WallHoldProducts",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_WallHoldProducts_WallId_ProductId",
                table: "WallHoldProducts",
                columns: new[] { "WallId", "ProductId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WallHoldProducts");

            migrationBuilder.DropColumn(
                name: "Mount",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "SetMemberId",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "CreatedOnWallId",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "Mounts",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "Prices",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "SetMembers",
                table: "HoldProducts");
        }
    }
}
