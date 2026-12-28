using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddGradeDiscussions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GradeDiscussions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BoulderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Lap = table.Column<int>(type: "integer", nullable: false),
                    SetGrade = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvedGrade = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeDiscussions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradeDiscussions_Boulders_BoulderId",
                        column: x => x.BoulderId,
                        principalTable: "Boulders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GradeDiscussionMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DiscussionId = table.Column<Guid>(type: "uuid", nullable: false),
                    BoulderId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeDiscussionMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradeDiscussionMessages_Boulders_BoulderId",
                        column: x => x.BoulderId,
                        principalTable: "Boulders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GradeDiscussionMessages_GradeDiscussions_DiscussionId",
                        column: x => x.DiscussionId,
                        principalTable: "GradeDiscussions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GradeDiscussionMessages_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GradeDiscussionMessages_BoulderId",
                table: "GradeDiscussionMessages",
                column: "BoulderId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeDiscussionMessages_DiscussionId",
                table: "GradeDiscussionMessages",
                column: "DiscussionId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeDiscussionMessages_UserId",
                table: "GradeDiscussionMessages",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeDiscussionMessages_UserId_ClientRequestId",
                table: "GradeDiscussionMessages",
                columns: new[] { "UserId", "ClientRequestId" },
                unique: true,
                filter: "\"ClientRequestId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GradeDiscussions_BoulderId",
                table: "GradeDiscussions",
                column: "BoulderId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeDiscussions_BoulderId_Lap",
                table: "GradeDiscussions",
                columns: new[] { "BoulderId", "Lap" },
                unique: true,
                filter: "\"ResolvedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GradeDiscussionMessages");

            migrationBuilder.DropTable(
                name: "GradeDiscussions");
        }
    }
}
