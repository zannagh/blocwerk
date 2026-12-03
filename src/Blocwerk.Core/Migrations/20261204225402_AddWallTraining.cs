using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddWallTraining : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TrainingAccesses",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnabledByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnabledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingAccesses", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_TrainingAccesses_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrainingProjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    ImageFile = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PreviewFile = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ImageHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ImageWidth = table.Column<int>(type: "integer", nullable: false),
                    ImageHeight = table.Column<int>(type: "integer", nullable: false),
                    StoredBytes = table.Column<long>(type: "bigint", nullable: false),
                    SimilarityHash = table.Column<long>(type: "bigint", nullable: false),
                    MirrorSimilarityHash = table.Column<long>(type: "bigint", nullable: false),
                    Sharpness = table.Column<double>(type: "double precision", nullable: false),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    RightsDetail = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LicenceName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LicenceText = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    AuthorCredit = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    StatementVersion = table.Column<int>(type: "integer", nullable: true),
                    StatementAcceptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DetectionState = table.Column<int>(type: "integer", nullable: false),
                    DetectionError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProposalJson = table.Column<string>(type: "text", nullable: true),
                    DraftJson = table.Column<string>(type: "text", nullable: true),
                    EditStamp = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingProjects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrainingProjects_Users_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingProjects_OwnerUserId_ImageHash",
                table: "TrainingProjects",
                columns: new[] { "OwnerUserId", "ImageHash" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrainingAccesses");

            migrationBuilder.DropTable(
                name: "TrainingProjects");
        }
    }
}
