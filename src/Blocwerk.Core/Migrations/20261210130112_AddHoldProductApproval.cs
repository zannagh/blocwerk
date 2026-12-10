using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldProductApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Approval",
                table: "HoldProducts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ProposalApproval",
                table: "HoldProducts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposedBuyUrl",
                table: "HoldProducts",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "ProposedImage",
                table: "HoldProducts",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposedImageContentType",
                table: "HoldProducts",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "ProposedImageSha256",
                table: "HoldProducts",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposedName",
                table: "HoldProducts",
                type: "character varying(96)",
                maxLength: 96,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Approval",
                table: "HoldManufacturers",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Approval",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "ProposalApproval",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "ProposedBuyUrl",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "ProposedImage",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "ProposedImageContentType",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "ProposedImageSha256",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "ProposedName",
                table: "HoldProducts");

            migrationBuilder.DropColumn(
                name: "Approval",
                table: "HoldManufacturers");
        }
    }
}
