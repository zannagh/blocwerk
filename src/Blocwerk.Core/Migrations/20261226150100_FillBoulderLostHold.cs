// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Migrations;

/// <summary>
/// Fills <c>Boulders.LostHold</c> for the boulders retired before the column existed, from the change journal. Writes that
/// column and nothing else, and may run again. A migration of its own and outside a transaction: the lock that adding the
/// column took is released before the journal is read, and the update locks only the boulders it writes.
/// </summary>
[DbContext(typeof(BlocwerkDbContext))]
[Migration("20261226150100_FillBoulderLostHold")]
public sealed class FillBoulderLostHold : Migration
{
    /// <summary>
    /// A historic boulder has lost a hold when one batch took a hold out of it and deleted that hold, and either retired the
    /// boulder with it or is of a kind that never moves a boulder off a hold it deletes (it was historic already). A merge does.
    /// Not counted: a reverted batch, a hold that is back, and a loss before the boulder was last in use again (revised).
    /// Boulders retired before the journal began (13 September 2026) stay false.
    /// </summary>
    public const string Sql = """
        WITH candidate AS MATERIALIZED (
            SELECT "Id" FROM "Boulders" WHERE "IsHistoric" AND NOT "LostHold"
        ), row_change AS MATERIALIZED (
            SELECT e."BatchId", e."EntityType", e."Op", e."KeyJson", e."CreatedAt", b."Label",
                   e."EntityType" = 'Boulder' AND e."AfterJson" LIKE '%"IsHistoric":true%' AS retires,
                   e."EntityType" = 'Boulder' AND e."AfterJson" LIKE '%"IsHistoric":false%' AS returns
            FROM "ChangeJournalEntries" e
            JOIN "ChangeJournalBatches" b ON b."Id" = e."BatchId" AND b."Status" <> 1
            WHERE (e."EntityType" IN ('BoulderHold', 'Hold') AND e."Op" = 2)
               OR (e."EntityType" = 'Boulder' AND e."Op" = 1 AND e."AfterJson" LIKE '%"IsHistoric":%')
        ), taken_out AS MATERIALIZED (
            SELECT "BatchId", "CreatedAt", "Label",
                   ("KeyJson"::jsonb ->> 'BoulderId')::uuid AS boulder, ("KeyJson"::jsonb ->> 'HoldId')::uuid AS hold
            FROM row_change WHERE "EntityType" = 'BoulderHold'
        ), deleted_hold AS MATERIALIZED (
            SELECT "BatchId", ("KeyJson"::jsonb ->> 'Id')::uuid AS hold FROM row_change WHERE "EntityType" = 'Hold'
        ), boulder_change AS MATERIALIZED (
            SELECT "BatchId", "CreatedAt", retires, returns, ("KeyJson"::jsonb ->> 'Id')::uuid AS boulder
            FROM row_change WHERE "EntityType" = 'Boulder'
        ), lost AS MATERIALIZED (
            SELECT DISTINCT t.boulder
            FROM taken_out t
            JOIN candidate c ON c."Id" = t.boulder
            JOIN deleted_hold d ON d."BatchId" = t."BatchId" AND d.hold = t.hold
            WHERE (t."Label" IN ('hold-delete', 'look-over-remove-kept', 'panel-crop', 'panel-confirm', 'wall-update')
                   OR EXISTS (SELECT 1 FROM boulder_change r WHERE r."BatchId" = t."BatchId" AND r.boulder = t.boulder AND r.retires))
              AND NOT EXISTS (SELECT 1 FROM boulder_change r WHERE r.boulder = t.boulder AND r.returns AND r."CreatedAt" > t."CreatedAt")
              AND NOT EXISTS (SELECT 1 FROM "Holds" h WHERE h."Id" = t.hold)
        )
        UPDATE "Boulders" SET "LostHold" = TRUE
        WHERE "Id" IN (SELECT boulder FROM lost) AND "IsHistoric" AND NOT "LostHold";
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Sql, suppressTransaction: true);

    /// <summary>Nothing to take back: the column goes with the migration before.</summary>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
