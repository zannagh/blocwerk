using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddTrainingBundleRights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AuthorCredit",
                table: "TrainingBundles",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LicenceName",
                table: "TrainingBundles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LicenceText",
                table: "TrainingBundles",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RejectedByUserId",
                table: "TrainingBundles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsDetail",
                table: "TrainingBundles",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "TrainingBundles",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AuthorCredit",
                table: "TrainingBundles");

            migrationBuilder.DropColumn(
                name: "LicenceName",
                table: "TrainingBundles");

            migrationBuilder.DropColumn(
                name: "LicenceText",
                table: "TrainingBundles");

            migrationBuilder.DropColumn(
                name: "RejectedByUserId",
                table: "TrainingBundles");

            migrationBuilder.DropColumn(
                name: "RightsDetail",
                table: "TrainingBundles");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "TrainingBundles");
        }
    }
}
