// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>An undo with nothing done since: the old wall is back as a new version, and nothing is gone from the history.</summary>
public class WallUndoTests
{
    [Fact]
    public async Task BringsBackPhotoHoldsBouldersAndLinks()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.UndoAsync();

        Assert.Equal(1, preview.Panels);
        Assert.Empty(preview.BouldersKept);
        Assert.Empty(preview.BouldersEdited);
        Assert.Empty(preview.HoldsLeft);
        await using var db = s.H.CreateContext();
        var wall = await db.Walls.SingleAsync(w => w.Id == s.WallId);
        Assert.Equal(4, wall.CurrentGeneration);
        Assert.Equal(new byte[] { 1, 2, 3 }, wall.Photo);
        var live = await (await LiveWallHolds.QueryAsync(db, s.WallId)).ToListAsync();
        Assert.Equal(["Old 0", "Old 1", "Old 2", "Old 3"], live.Select(h => h.Name!).Order());
        Assert.Equal(0.2, live.Single(h => h.Name == "Old 0").X, 6);

        var (zero, one, two) = (await s.CopyOfAsync(0), await s.CopyOfAsync(1), await s.CopyOfAsync(2));
        Assert.Equal(new[] { zero, one }.Order(), (await s.HoldsOfAsync(s.Plain)).Order());
        Assert.Equal(new[] { zero, s.Old[3] }.Order(), (await s.HoldsOfAsync(s.Span)).Order());
        Assert.Equal([two], await s.HoldsOfAsync(s.Frozen));
        foreach (var id in new[] { s.Plain, s.Span, s.Frozen })
        {
            var boulder = await s.BoulderAsync(id);
            Assert.False(boulder.IsHistoric);
            Assert.False(boulder.NeedsReview);
            Assert.Equal(4, boulder.Generation);
        }

        var link = await db.HoldLinks.SingleAsync();
        Assert.Equal(new[] { zero, s.Old[3] }.Order(), new[] { link.HoldAId, link.HoldBId }.Order());
    }

    [Fact]
    public async Task NothingLeavesTheHistory()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await using var before = s.H.CreateContext();
        var holds = await before.Holds.Select(h => h.Id).ToListAsync();
        var lineage = await before.HoldGenerationLinks.Select(l => l.Id).ToListAsync();

        await s.UndoAsync();

        await using var db = s.H.CreateContext();
        Assert.Empty(holds.Except(await db.Holds.Select(h => h.Id).ToListAsync()));
        Assert.Empty(lineage.Except(await db.HoldGenerationLinks.Select(l => l.Id).ToListAsync()));
        Assert.Equal(new byte[] { 7, 8, 9 }, (await db.WallPanels.SingleAsync(p => p.Id == s.UndonePanelId)).Photo);
        Assert.Equal(new byte[] { 7, 8, 9 }, (await db.WallResets.SingleAsync(r => r.Generation == 3)).PreviousPhoto);
        var record = await db.WallUpdateRecords.SingleAsync();
        Assert.Equal(s.H.Owner.Id, record.UndoneByUserId);
        Assert.Equal(4, record.UndoneToGeneration);
        Assert.NotNull(record.UndoSummaryJson);
    }

    [Fact]
    public async Task OnlyOnce_AndOnlyTheLatest()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.UndoAsync();

        Assert.Null(await s.Service().PreviewAsync(s.WallId));
        await Assert.ThrowsAsync<UserFacingException>(() => s.Service().UndoAsync(s.WallId, preview.RecordId, preview.Version));
    }

    [Fact]
    public async Task AFullRevisionUndoneBringsTheArchivedBouldersBack()
    {
        using var s = await UndoScenario.UpdatedAsync();

        // As a full revision leaves it: archived by the update, on the old hold.
        await s.EditAsync(async db =>
        {
            var record = await db.WallUpdateRecords.SingleAsync();
            var after = Core.WallUndo.WallState.FromJson(record.AfterJson!);
            record.AfterJson = (after with
            {
                Boulders = after.Boulders.Select(b => b.Id == s.Frozen ? b with { Archived = true } : b).ToList(),
            }).ToJson();
            (await db.Boulders.SingleAsync(b => b.Id == s.Frozen)).IsArchived = true;
        });

        await s.UndoAsync();

        var boulder = await s.BoulderAsync(s.Frozen);
        Assert.False(boulder.IsArchived);
        Assert.False(boulder.IsHistoric);
    }

    [Fact]
    public async Task TheMarksOfABoulderComeBackAsTheyWere()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(async db =>
        {
            var row = await db.BoulderHolds.SingleAsync(bh => bh.BoulderId == s.Plain && bh.HoldId == s.TwinId);
            row.Type = HoldType.Start;
        });

        var preview = await s.UndoAsync();

        Assert.Equal(["Plain"], preview.BouldersEdited);
        var zero = await s.CopyOfAsync(0);
        await using var db = s.H.CreateContext();
        Assert.Equal(HoldType.Start, (await db.BoulderHolds.SingleAsync(bh => bh.BoulderId == s.Plain && bh.HoldId == zero)).Type);
        Assert.True((await s.BoulderAsync(s.Plain)).NeedsReview);
    }
}
