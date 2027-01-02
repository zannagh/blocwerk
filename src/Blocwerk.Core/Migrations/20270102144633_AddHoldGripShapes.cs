using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldGripShapes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FrameId",
                table: "HoldProductModels",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "Grips",
                table: "HoldProductModels",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HoldGripPaints",
                columns: table => new
                {
                    Sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false),
                    TouchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HoldGripPaints", x => x.Sha256);
                });

            // Shapes there already: the same file is the same frame. A turn needs one, so none may stay empty.
            migrationBuilder.Sql(
                """
                UPDATE "HoldProductModels" SET "FrameId" = encode(substring("Sha256" from 1 for 16), 'hex')::uuid
                WHERE length("Sha256") >= 16;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HoldGripPaints");

            migrationBuilder.DropColumn(
                name: "FrameId",
                table: "HoldProductModels");

            migrationBuilder.DropColumn(
                name: "Grips",
                table: "HoldProductModels");
        }
    }
}
