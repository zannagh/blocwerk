using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldProducts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "HoldProductId",
                table: "Holds",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HoldManufacturers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MatchKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MergedIntoId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HoldManufacturers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HoldManufacturers_HoldManufacturers_MergedIntoId",
                        column: x => x.MergedIntoId,
                        principalTable: "HoldManufacturers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HoldManufacturers_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "HoldProducts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ManufacturerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: false),
                    MatchKey = table.Column<string>(type: "character varying(96)", maxLength: 96, nullable: false),
                    BuyUrl = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    Image = table.Column<byte[]>(type: "bytea", nullable: true),
                    ImageContentType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ImageSha256 = table.Column<byte[]>(type: "bytea", nullable: true),
                    MergedIntoId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HoldProducts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HoldProducts_HoldManufacturers_ManufacturerId",
                        column: x => x.ManufacturerId,
                        principalTable: "HoldManufacturers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HoldProducts_HoldProducts_MergedIntoId",
                        column: x => x.MergedIntoId,
                        principalTable: "HoldProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HoldProducts_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Holds_HoldProductId",
                table: "Holds",
                column: "HoldProductId");

            migrationBuilder.CreateIndex(
                name: "IX_HoldManufacturers_CreatedByUserId",
                table: "HoldManufacturers",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_HoldManufacturers_MatchKey",
                table: "HoldManufacturers",
                column: "MatchKey",
                unique: true,
                filter: "\"MergedIntoId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HoldManufacturers_MergedIntoId",
                table: "HoldManufacturers",
                column: "MergedIntoId");

            migrationBuilder.CreateIndex(
                name: "IX_HoldProducts_CreatedByUserId",
                table: "HoldProducts",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_HoldProducts_ManufacturerId_MatchKey",
                table: "HoldProducts",
                columns: new[] { "ManufacturerId", "MatchKey" },
                unique: true,
                filter: "\"MergedIntoId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HoldProducts_MergedIntoId",
                table: "HoldProducts",
                column: "MergedIntoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Holds_HoldProducts_HoldProductId",
                table: "Holds",
                column: "HoldProductId",
                principalTable: "HoldProducts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Holds_HoldProducts_HoldProductId",
                table: "Holds");

            migrationBuilder.DropTable(
                name: "HoldProducts");

            migrationBuilder.DropTable(
                name: "HoldManufacturers");

            migrationBuilder.DropIndex(
                name: "IX_Holds_HoldProductId",
                table: "Holds");

            migrationBuilder.DropColumn(
                name: "HoldProductId",
                table: "Holds");
        }
    }
}
