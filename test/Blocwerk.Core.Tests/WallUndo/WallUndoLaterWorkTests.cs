// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Work done after the update is kept, or named before the undo: it never disappears silently.</summary>
public class WallUndoLaterWorkTests
{
    [Fact]
    public async Task BoulderEditedWithAHoldThatHasNoOldHold_StaysAsHistory_Named()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(db =>
        {
            db.BoulderHolds.Add(new BoulderHold { BoulderId = s.Plain, HoldId = s.NewHoldId });
            return Task.CompletedTask;
        });
        var held = await s.HoldsOfAsync(s.Plain);

        var preview = await s.UndoAsync();

        Assert.Equal(["Plain"], preview.BouldersKept);
        Assert.Equal(held.Order(), (await s.HoldsOfAsync(s.Plain)).Order());
        var boulder = await s.BoulderAsync(s.Plain);
        Assert.True(boulder.IsHistoric);
        Assert.Equal(3, boulder.Generation);
    }

    [Fact]
    public async Task BoulderEditedSince_KeepsTheEdit()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db => db.BoulderHolds.Remove(
            await db.BoulderHolds.SingleAsync(bh => bh.BoulderId == s.Plain && bh.HoldId != s.TwinId)));

        var preview = await s.UndoAsync();

        Assert.Equal(["Plain"], preview.BouldersEdited);
        Assert.Equal([await s.CopyOfAsync(0)], await s.HoldsOfAsync(s.Plain));
        Assert.True((await s.BoulderAsync(s.Plain)).NeedsReview);
    }

    [Fact]
    public async Task NewBoulder_ComesAlongOrIsNamed()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var moves = await s.AddBoulderAsync("Moves", s.TwinId);
        var stays = await s.AddBoulderAsync("Stays", s.TwinId, s.NewHoldId);
        await s.EditAsync(db =>
        {
            db.Attempts.Add(new Attempt { BoulderId = stays, UserId = s.H.Owner.Id });
            return Task.CompletedTask;
        });

        var preview = await s.UndoAsync();

        Assert.Equal(["Moves"], preview.BouldersEdited);
        Assert.Equal(["Stays"], preview.BouldersKept);
        Assert.Equal([await s.CopyOfAsync(0)], await s.HoldsOfAsync(moves));
        Assert.False((await s.BoulderAsync(moves)).IsHistoric);
        Assert.Equal(new[] { s.TwinId, s.NewHoldId }.Order(), (await s.HoldsOfAsync(stays)).Order());
        Assert.True((await s.BoulderAsync(stays)).IsHistoric);
        await using var db = s.H.CreateContext();
        Assert.Equal(1, await db.Attempts.CountAsync(a => a.BoulderId == stays));
    }

    [Fact]
    public async Task SomeoneElsesDraft_IsNotNamed()
    {
        using var s = await UndoScenario.UpdatedAsync();
        s.H.ActingUser = s.H.Owner;
        var other = new User { Identifier = "other@test", DisplayName = "Other" };
        var id = await s.AddBoulderAsync("Secret", s.NewHoldId);
        await s.EditAsync(async db =>
        {
            db.Users.Add(other);
            var boulder = await db.Boulders.SingleAsync(b => b.Id == id);
            (boulder.IsDraft, boulder.CreatedByUserId) = (true, other.Id);
        });

        Assert.Equal(["Someone's unpublished draft"], (await s.PreviewAsync()).BouldersKept);
    }

    [Fact]
    public async Task HoldsEditedOrAddedSince_AreNamed_AndStayOnTheUndoneVersion()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db =>
        {
            (await db.Holds.SingleAsync(h => h.Id == s.TwinId)).Color = "green";
            db.Holds.Add(new Hold { WallId = s.WallId, WallPanelId = s.UndonePanelId, X = 0.5, Y = 0.5, Generation = 3, Name = "Added" });
        });

        var preview = await s.UndoAsync();

        Assert.Equal(["Added (centre panel)", "Old 0 (centre panel)"], preview.HoldsLeft);
        await using var db = s.H.CreateContext();
        Assert.Equal("green", (await db.Holds.SingleAsync(h => h.Id == s.TwinId)).Color);
        var zero = await s.CopyOfAsync(0);
        Assert.Null((await db.Holds.SingleAsync(h => h.Id == zero)).Color);
    }

    [Fact]
    public async Task PlacementWrittenByTheAppSince_IsNotAnEdit()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db => (await db.Holds.SingleAsync(h => h.Id == s.TwinId)).PlaneAMm = 99);
        Assert.Empty((await s.PreviewAsync()).HoldsLeft);
    }

    [Fact]
    public async Task BoulderArchivedSince_StaysArchived()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db => (await db.Boulders.SingleAsync(b => b.Id == s.Plain)).IsArchived = true);
        await s.UndoAsync();
        Assert.True((await s.BoulderAsync(s.Plain)).IsArchived);
        Assert.Equal(new[] { await s.CopyOfAsync(0), await s.CopyOfAsync(1) }.Order(), (await s.HoldsOfAsync(s.Plain)).Order());
    }

    [Fact]
    public async Task LinkRemovedSince_StaysRemoved()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db => db.HoldLinks.RemoveRange(await db.HoldLinks.ToListAsync()));
        await s.UndoAsync();
        await using var db = s.H.CreateContext();
        Assert.Equal(0, await db.HoldLinks.CountAsync());
    }

    [Fact]
    public async Task LinkMadeSinceWithoutAnOldHold_IsCounted()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(db =>
        {
            db.HoldLinks.Add(new HoldLink { WallId = s.WallId, HoldAId = s.NewHoldId, HoldBId = s.Old[3] });
            return Task.CompletedTask;
        });
        Assert.Equal(1, (await s.UndoAsync()).LinksLost);
    }

    [Fact]
    public async Task HoldDeletedSince_ItsBoulderGetsTheOldHoldBack()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db =>
        {
            await Data.HoldDeletion.PrepareHoldForDeleteAsync(db, s.TwinId);
            db.Holds.Remove(await db.Holds.SingleAsync(h => h.Id == s.TwinId));
        });
        Assert.Equal((true, true), await LostAsync(s, s.Plain));

        await s.UndoAsync();

        Assert.Equal((false, false), await LostAsync(s, s.Plain));
        Assert.Contains(await s.CopyOfAsync(0), await s.HoldsOfAsync(s.Plain));
        Assert.True((await s.BoulderAsync(s.Plain)).NeedsReview);
    }

    /// <summary>One the update does not touch, and one it does: what was lost before the update stays lost.</summary>
    [Fact]
    public async Task ABoulderThatHadLostAHoldBefore_HasStillLostItAfterTheUndo()
    {
        using var s = await UndoScenario.UpdatedAsync(beforeUpdate: x => x.EditAsync(async db =>
        {
            foreach (var b in await db.Boulders.Where(b => b.Id == x.Plain || b.Id == x.Frozen).ToListAsync())
            {
                (b.IsHistoric, b.LostHold) = (true, true);
            }
        }));

        await s.UndoAsync();

        Assert.Equal((true, true), await LostAsync(s, s.Plain));
        Assert.Equal((true, true), await LostAsync(s, s.Frozen));
        Assert.Equal((false, false), await LostAsync(s, s.Span));
    }

    /// <summary>One in use that an earlier update took a hold off, and that nobody signed off since.</summary>
    [Fact]
    public async Task ABoulderInUseThatIsAHoldShort_StillIsAfterTheUndo()
    {
        using var s = await UndoScenario.UpdatedAsync(beforeUpdate: x => x.EditAsync(async db =>
        {
            var boulder = await db.Boulders.SingleAsync(b => b.Id == x.Plain);
            (boulder.NeedsReview, boulder.LostHold) = (true, true);
        }));

        await s.UndoAsync();

        Assert.Equal((false, true), await LostAsync(s, s.Plain));
    }

    private static async Task<(bool Historic, bool Lost)> LostAsync(UndoScenario s, Guid id)
    {
        var boulder = await s.BoulderAsync(id);
        return (boulder.IsHistoric, boulder.LostHold);
    }
}
