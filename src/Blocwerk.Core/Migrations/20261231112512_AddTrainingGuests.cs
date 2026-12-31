// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// Visitors without an account, and training photos owned by one or by nobody. An older version cannot read a photo
/// without a user: remove those rows before going back to one (docs/wall-training.md).
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261231112512_AddTrainingGuests")]
public sealed class AddTrainingGuests : Migration
{
    private const string Projects = "TrainingProjects";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TrainingGuests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                SecretHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                NoticeVersion = table.Column<int>(type: "integer", nullable: false),
                NoticeReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_TrainingGuests", x => x.Id));
        migrationBuilder.CreateIndex(name: "IX_TrainingGuests_SecretHash", table: "TrainingGuests", column: "SecretHash", unique: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "OwnerUserId", table: Projects, type: "uuid", nullable: true, oldClrType: typeof(Guid), oldType: "uuid");
        migrationBuilder.AddColumn<Guid>(name: "OwnerGuestId", table: Projects, type: "uuid", nullable: true);
        migrationBuilder.CreateIndex(
            name: "IX_TrainingProjects_OwnerGuestId_ImageHash", table: Projects, columns: ["OwnerGuestId", "ImageHash"]);
        migrationBuilder.AddCheckConstraint(
            name: "CK_TrainingProjects_OneOwner", table: Projects, sql: """
                "OwnerUserId" IS NULL OR "OwnerGuestId" IS NULL
                """);
        migrationBuilder.AddForeignKey(
            name: "FK_TrainingProjects_TrainingGuests_OwnerGuestId",
            table: Projects,
            column: "OwnerGuestId",
            principalTable: "TrainingGuests",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Without the columns every photo needs a user. Their versions go with them, their files with the daily sweep.
        migrationBuilder.Sql("""DELETE FROM "TrainingProjects" WHERE "OwnerUserId" IS NULL;""");
        migrationBuilder.DropForeignKey(name: "FK_TrainingProjects_TrainingGuests_OwnerGuestId", table: Projects);
        migrationBuilder.DropIndex(name: "IX_TrainingProjects_OwnerGuestId_ImageHash", table: Projects);
        migrationBuilder.DropCheckConstraint(name: "CK_TrainingProjects_OneOwner", table: Projects);
        migrationBuilder.DropColumn(name: "OwnerGuestId", table: Projects);
        migrationBuilder.DropTable(name: "TrainingGuests");
        migrationBuilder.AlterColumn<Guid>(
            name: "OwnerUserId", table: Projects, type: "uuid", nullable: false, oldClrType: typeof(Guid), oldType: "uuid", oldNullable: true);
    }
}
