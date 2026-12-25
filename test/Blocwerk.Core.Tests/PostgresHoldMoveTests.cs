// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The hold-move columns on the lineage link and the <c>BoulderHoldMoves</c> table on a real PostgreSQL: the migration
/// SQL, the nullable enum columns and the SET NULL foreign keys when a hold of a recorded move is later deleted.
/// </summary>
[Trait("Db", "Postgres")]
public class PostgresHoldMoveTests
{
    [PostgresFact]
    public async Task APromotedMove_IsStored_AndSurvivesTheDeletionOfItsHolds()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1340);

        await s.Service.PromoteAsync(s.WallId, HoldMovePromoteTests.Confirm(s, Blocwerk.Core.Enums.CarryKind.Changed), s.SessionId);

        await using (var db = h.CreateContext())
        {
            var link = await db.HoldGenerationLinks.SingleAsync(l => l.OldHoldId == s.OldMover);
            Assert.Equal((HoldMoveOutcome.Removed, HoldMoveSource.ThreeD), (link.MoveOutcome, link.MoveSource));
            Assert.Equal(340, link.MoveDistanceMm!.Value, 1);
            var move = await db.BoulderHoldMoves.SingleAsync();
            Assert.Equal((s.OldMover, s.NewMover, HoldType.Start), (move.OldHoldId, move.NewHoldId, move.Type));
        }

        // Deleting the successor nulls that end of the record instead of failing or deleting the row.
        await using (var db = h.CreateContext())
        {
            await HoldDeletion.PrepareHoldForDeleteAsync(db, s.NewMover);
            db.Holds.Remove(await db.Holds.SingleAsync(x => x.Id == s.NewMover));
            await db.SaveChangesAsync();
        }

        await using (var db = h.CreateContext())
        {
            var move = await db.BoulderHoldMoves.SingleAsync();
            Assert.Null(move.NewHoldId);
            Assert.Equal(s.OldMover, move.OldHoldId);
        }
    }

    [PostgresFact]
    public async Task TheAppsNumberOfMovedHolds_IsWhatTheBoulderPageLists()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1060);
        await s.Service.PromoteAsync(s.WallId, HoldMovePromoteTests.Confirm(s, CarryKind.Changed), s.SessionId);
        await using (var db = h.CreateContext())
        {
            // A lost hold nobody has looked for counts; one that somebody saw is still there does not.
            db.BoulderHoldMoves.AddRange(Lost(s, s.OldStayer, null), Lost(s, s.Extra[0].Old, HoldMoveOutcome.Stayed));
            await db.SaveChangesAsync();
        }

        var controller = new DeviceBoulderMetaController(h.DbContextFactory, h.CurrentUser)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
        var answer = Assert.IsType<OkObjectResult>(await controller.Get(s.WallId, default));

        var meta = Assert.Single(Assert.IsType<List<DeviceBoulderMeta>>(answer.Value));
        Assert.Equal((2, true), (meta.MovedHolds, meta.CanArchive));
        Assert.Equal(2, (await h.BoulderService.GetBoulderMovesAsync(s.BoulderId)).Count);
    }

    private static BoulderHoldMove Lost(HoldMovePromoteTests.Scenario s, Guid holdId, HoldMoveOutcome? seen) => new()
    {
        WallId = s.WallId,
        BoulderId = s.BoulderId,
        OldHoldId = holdId,
        Outcome = HoldMoveOutcome.NotFound,
        RemeasuredOutcome = seen,
        FromGeneration = 2,
        ToGeneration = 3,
    };
}
