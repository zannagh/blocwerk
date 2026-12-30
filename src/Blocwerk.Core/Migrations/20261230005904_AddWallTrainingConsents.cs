using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddWallTrainingConsents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourcePanelId",
                table: "TrainingProjects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceWallId",
                table: "TrainingProjects",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WallTrainingConsents",
                columns: table => new
                {
                    WallId = table.Column<Guid>(type: "uuid", nullable: false),
                    GivenByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    GivenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TextVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WallTrainingConsents", x => x.WallId);
                    table.ForeignKey(
                        name: "FK_WallTrainingConsents_Users_GivenByUserId",
                        column: x => x.GivenByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WallTrainingConsents_Walls_WallId",
                        column: x => x.WallId,
                        principalTable: "Walls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingProjects_SourcePanelId",
                table: "TrainingProjects",
                column: "SourcePanelId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingProjects_SourceWallId",
                table: "TrainingProjects",
                column: "SourceWallId");

            migrationBuilder.CreateIndex(
                name: "IX_WallTrainingConsents_GivenByUserId",
                table: "WallTrainingConsents",
                column: "GivenByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WallTrainingConsents");

            migrationBuilder.DropIndex(
                name: "IX_TrainingProjects_SourcePanelId",
                table: "TrainingProjects");

            migrationBuilder.DropIndex(
                name: "IX_TrainingProjects_SourceWallId",
                table: "TrainingProjects");

            migrationBuilder.DropColumn(
                name: "SourcePanelId",
                table: "TrainingProjects");

            migrationBuilder.DropColumn(
                name: "SourceWallId",
                table: "TrainingProjects");
        }
    }
}
