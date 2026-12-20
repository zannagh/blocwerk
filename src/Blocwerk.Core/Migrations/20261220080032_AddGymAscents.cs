using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <inheritdoc />
    public partial class AddGymAscents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "WallId",
                table: "ClimbingSessions",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "GymId",
                table: "ClimbingSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GymAscents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    GymId = table.Column<Guid>(type: "uuid", nullable: true),
                    Grade = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    LoggedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymAscents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GymAscents_Activities_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "Activities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_GymAscents_Gyms_GymId",
                        column: x => x.GymId,
                        principalTable: "Gyms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_GymAscents_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClimbingSessions_GymId",
                table: "ClimbingSessions",
                column: "GymId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ClimbingSessions_WallOrGym",
                table: "ClimbingSessions",
                sql: "(\"WallId\" IS NULL) <> (\"GymId\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_GymAscents_ActivityId",
                table: "GymAscents",
                column: "ActivityId");

            migrationBuilder.CreateIndex(
                name: "IX_GymAscents_GymId",
                table: "GymAscents",
                column: "GymId");

            migrationBuilder.CreateIndex(
                name: "IX_GymAscents_UserId_ClientRequestId",
                table: "GymAscents",
                columns: new[] { "UserId", "ClientRequestId" },
                unique: true,
                filter: "\"ClientRequestId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GymAscents_UserId_LoggedAt",
                table: "GymAscents",
                columns: new[] { "UserId", "LoggedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_ClimbingSessions_Gyms_GymId",
                table: "ClimbingSessions",
                column: "GymId",
                principalTable: "Gyms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClimbingSessions_Gyms_GymId",
                table: "ClimbingSessions");

            migrationBuilder.DropTable(
                name: "GymAscents");

            migrationBuilder.DropIndex(
                name: "IX_ClimbingSessions_GymId",
                table: "ClimbingSessions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ClimbingSessions_WallOrGym",
                table: "ClimbingSessions");

            migrationBuilder.DropColumn(
                name: "GymId",
                table: "ClimbingSessions");

            migrationBuilder.AlterColumn<Guid>(
                name: "WallId",
                table: "ClimbingSessions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
