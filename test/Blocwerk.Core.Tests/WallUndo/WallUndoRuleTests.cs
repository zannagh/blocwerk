// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Which record counts, holds with more than one old hold, older walls, and boulders the undo leaves alone.</summary>
public class WallUndoRuleTests
{
    [Fact]
    public async Task AnUpdateIsOnlyOffered_WhileTheWallIsStillAtItsVersion()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db => (await db.Walls.SingleAsync(w => w.Id == s.WallId)).CurrentGeneration = 4);

        Assert.Null(await s.Service().PreviewAsync(s.WallId));
    }

    [Fact]
    public async Task AHoldMergedSince_ThatAlsoCarriesAnOldHoldTheBoulderKeeps_DoesNotMakeItHistoric()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var copyOfOne = await SuccessorAsync(s, 1);

        // The update's twin of hold 0 was merged into the successor of hold 1, as the duplicate tool does.
        await s.EditAsync(async db =>
        {
            (await db.HoldGenerationLinks.SingleAsync(l => l.OldHoldId == s.Old[0])).NewHoldId = copyOfOne;
            db.BoulderHolds.Remove(await db.BoulderHolds.SingleAsync(bh => bh.BoulderId == s.Span && bh.HoldId == s.TwinId));
            db.BoulderHolds.Add(new BoulderHold { BoulderId = s.Span, HoldId = copyOfOne });
        });

        var preview = await s.UndoAsync();

        Assert.DoesNotContain("Span", preview.BouldersKept);
        Assert.False((await s.BoulderAsync(s.Span)).IsHistoric);
        Assert.Equal(new[] { await s.CopyOfAsync(0), s.Old[3] }.Order(), (await s.HoldsOfAsync(s.Span)).Order());
    }

    [Fact]
    public async Task AnAddedHoldWithTwoOldHolds_IsNotGuessed_TheBoulderStaysWithTheUndoneVersion()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var copyOfOne = await SuccessorAsync(s, 1);
        await s.EditAsync(async db =>
        {
            (await db.HoldGenerationLinks.SingleAsync(l => l.OldHoldId == s.Old[0])).NewHoldId = copyOfOne;
            db.BoulderHolds.Add(new BoulderHold { BoulderId = s.Frozen, HoldId = copyOfOne });
        });

        Assert.Contains("Frozen", (await s.UndoAsync()).BouldersKept);
        Assert.True((await s.BoulderAsync(s.Frozen)).IsHistoric);
    }

    [Fact]
    public async Task AnOldCentreHoldWithoutAPanel_ComesBackOnTheCentre()
    {
        Guid legacy = default;
        using var s = await UndoScenario.UpdatedAsync(beforeUpdate: x => x.EditAsync(db =>
        {
            var hold = new Hold { WallId = x.WallId, X = 0.7, Y = 0.7, Generation = 2, Name = "Legacy" };
            db.Holds.Add(hold);
            legacy = hold.Id;
            return Task.CompletedTask;
        }));

        await s.UndoAsync();

        await using var db = s.H.CreateContext();
        var copy = (await db.HoldGenerationLinks.SingleAsync(l => l.OldHoldId == legacy && l.ToGeneration == 4)).NewHoldId;
        var centre = await db.WallPanels.SingleAsync(p => p.Generation == 4 && p.Col == 0 && p.Row == 0);
        Assert.Equal(centre.Id, (await db.Holds.SingleAsync(h => h.Id == copy)).WallPanelId);
    }

    [Fact]
    public async Task ABoulderInUse_MaySaveTheHoldsItAlreadyHas()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db =>
        {
            db.BoulderHolds.RemoveRange(await db.BoulderHolds.Where(bh => bh.BoulderId == s.Plain).ToListAsync());
            db.BoulderHolds.Add(new BoulderHold { BoulderId = s.Plain, HoldId = s.Old[1] });
        });

        await s.H.BoulderService.ReviseBoulderAsync(s.Plain, [new(s.Old[1])], name: "Renamed");

        Assert.Equal("Renamed", (await s.BoulderAsync(s.Plain)).Name);
    }

    [Fact]
    public async Task AHistoricBoulderTheUpdateDidNotTouch_StaysAsItIs()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var id = await s.AddBoulderAsync("Old history", s.TwinId);
        await s.EditAsync(async db => (await db.Boulders.SingleAsync(b => b.Id == id)).IsHistoric = true);

        await s.UndoAsync();

        var boulder = await s.BoulderAsync(id);
        Assert.True(boulder.IsHistoric);
        Assert.Equal(3, boulder.Generation);
        Assert.Equal([s.TwinId], await s.HoldsOfAsync(id));
    }

    private static async Task<Guid> SuccessorAsync(UndoScenario s, int index)
    {
        await using var db = s.H.CreateContext();
        var old = s.Old[index];
        return (await db.HoldGenerationLinks.SingleAsync(l => l.OldHoldId == old && l.ToGeneration == 3)).NewHoldId!.Value;
    }
}
