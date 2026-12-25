// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A boulder marked for review and archived by hand is left alone by the wall's updates. When it comes back after one that
/// took its holds away, it is historic, as the update would have made it: revised onto the new holds, never signed off as
/// it is. While its holds are still the wall's, it comes back as it was.
/// </summary>
public class BoulderRestoreAfterUpdateTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ArchivedByHand_ThenAnUpdateOfItsPanel_ThenRestored_IsHistoric_AndCannotBeSignedOff(bool fullRevision)
    {
        using var h = new WallTestHarness();
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1000);
        await MarkAndArchiveAsync(h, s.BoulderId);

        await using (var db = h.CreateContext())
        {
            await db.WallUpdateSessions.Where(x => x.Id == s.SessionId).ExecuteUpdateAsync(u => u.SetProperty(x => x.FullRevision, fullRevision));
        }

        await s.Service.PromoteAsync(s.WallId, fullRevision ? new BigUpdateConfirmation([], [], [], []) : HoldMovePromoteTests.Confirm(s), s.SessionId);
        await h.BoulderService.UnarchiveBoulderAsync(s.BoulderId);

        await AssertComesBackHistoricAsync(h, s.BoulderId);
    }

    [Fact]
    public async Task ArchivedByHand_ThenAnUpdateOfAnotherPanel_ThenRestored_IsAsBefore_WithItsMark()
    {
        using var h = new WallTestHarness();
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1000);
        var id = await BoulderOnAnotherPanelAsync(h, s.WallId);
        await MarkAndArchiveAsync(h, id);

        await s.Service.PromoteAsync(s.WallId, HoldMovePromoteTests.Confirm(s), s.SessionId);
        await h.BoulderService.UnarchiveBoulderAsync(id);

        var back = await ReadAsync(h, id);
        Assert.Equal((false, false, true), (back.IsArchived, back.IsHistoric, back.NeedsReview));
    }

    [Fact]
    public async Task ArchivedByHand_ThenOneOfItsHoldsIsDeleted_ThenRestored_IsHistoric()
    {
        using var h = new WallTestHarness();
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1000);
        await MarkAndArchiveAsync(h, s.BoulderId);

        await using (var db = h.CreateContext())
        {
            // It is in the archive already: no boulder on the wall was retired by this.
            Assert.Equal(0, await HoldDeletion.PrepareHoldForDeleteAsync(db, s.OldMover, clearNeedsReview: true));
            db.Holds.Remove(await db.Holds.SingleAsync(x => x.Id == s.OldMover));
            await db.SaveChangesAsync();
        }

        await h.BoulderService.UnarchiveBoulderAsync(s.BoulderId);

        await AssertComesBackHistoricAsync(h, s.BoulderId);
    }

    private static async Task AssertComesBackHistoricAsync(WallTestHarness h, Guid id)
    {
        var back = await ReadAsync(h, id);
        Assert.Equal((false, true, false), (back.IsArchived, back.IsHistoric, back.NeedsReview));
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ConfirmReviewAsync(id));
    }

    private static async Task MarkAndArchiveAsync(WallTestHarness h, Guid id)
    {
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == id).ExecuteUpdateAsync(u => u.SetProperty(b => b.NeedsReview, true));
        }

        await h.BoulderService.ArchiveBoulderAsync(id);
    }

    private static async Task<Guid> BoulderOnAnotherPanelAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        var panel = new WallPanel { WallId = wallId, Col = 1, Row = 0, Photo = [1], PhotoContentType = "image/jpeg", Generation = 2 };
        var hold = new Hold { WallId = wallId, WallPanelId = panel.Id, X = 0.5, Y = 0.5, Radius = 0.02, Generation = 2 };
        var boulder = new Boulder { WallId = wallId, Name = "Next door", CreatedByUserId = h.Owner.Id, Generation = 2 };
        db.WallPanels.Add(panel);
        db.Holds.Add(hold);
        db.Boulders.Add(boulder);
        db.BoulderHolds.Add(new BoulderHold { BoulderId = boulder.Id, HoldId = hold.Id });
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    private static async Task<Boulder> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == id);
    }
}
