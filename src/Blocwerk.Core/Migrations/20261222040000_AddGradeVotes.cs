// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// Votes on grades. Each open grade proposal becomes a vote that needs no log, with the proposal's id, so a page open during
/// the update still finds it. A setter's own proposal and anything that is no grade is left out. The proposals stay.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261222040000_AddGradeVotes")]
public sealed class AddGradeVotes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GradeVotes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                BoulderId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Lap = table.Column<int>(type: "integer", nullable: false),
                Grade = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Against = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                Settled = table.Column<bool>(type: "boolean", nullable: false),
                FromProposal = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GradeVotes", v => v.Id);
                table.ForeignKey("FK_GradeVotes_Boulders_BoulderId", v => v.BoulderId, "Boulders", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_GradeVotes_Users_UserId", v => v.UserId, "Users", "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("IX_GradeVotes_BoulderId_UserId_Lap", "GradeVotes", ["BoulderId", "UserId", "Lap"], unique: true);
        migrationBuilder.CreateIndex("IX_GradeVotes_UserId", "GradeVotes", "UserId");
        migrationBuilder.Sql(
            """
            INSERT INTO "GradeVotes" ("Id", "BoulderId", "UserId", "Lap", "Grade", "Against", "Settled", "FromProposal", "CreatedAt", "UpdatedAt")
            SELECT p."Id", p."BoulderId", p."ProposedByUserId", 1, p."ProposedGrade", LEFT(b."Grade", 16), FALSE, TRUE, p."CreatedAt", p."CreatedAt"
            FROM "GradeProposals" p
            JOIN "Boulders" b ON b."Id" = p."BoulderId"
            WHERE NOT p."IsResolved"
              AND p."ProposedByUserId" <> b."CreatedByUserId"
              AND NOT EXISTS (SELECT 1 FROM "BoulderSetters" s WHERE s."BoulderId" = b."Id" AND s."UserId" = p."ProposedByUserId")
              AND p."ProposedGrade" ~ '^(V(B|[0-9]|1[0-7])[+-]?|[2-9][ABC]?[+]?)$';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("GradeVotes");
}
