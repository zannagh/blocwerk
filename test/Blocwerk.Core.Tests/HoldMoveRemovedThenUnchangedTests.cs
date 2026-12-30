// <copyright file="HoldMoveRemovedThenUnchangedTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A boulder that lost a hold because it moved too far (a wall update takes it off): "Mark unchanged" on one of the holds
/// it kept says nothing about the one it lost, so it never takes the review away.
/// </summary>
public class HoldMoveRemovedThenUnchangedTests
{
    [Fact]
    public async Task MarkingAKeptHoldUnchanged_LeavesTheReview()
    {
        using var h = new WallTestHarness();
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1340);
        await s.Service.PromoteAsync(s.WallId, HoldMovePromoteTests.Confirm(s, CarryKind.Changed), s.SessionId);

        await h.WallService.RestoreBouldersForUnchangedHoldAsync(s.NewStayer);

        await using var db = h.CreateContext();
        Assert.True((await db.Boulders.SingleAsync(b => b.Id == s.BoulderId)).NeedsReview);
    }

    [Fact]
    public async Task NorAfterAKeptHoldWasMovedInTheEditorAndThenMarkedUnchanged()
    {
        using var h = new WallTestHarness();
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1340);
        await s.Service.PromoteAsync(s.WallId, HoldMovePromoteTests.Confirm(s, CarryKind.Changed), s.SessionId);
        await using (var before = h.CreateContext())
        {
            var hold = await before.Holds.SingleAsync(x => x.Id == s.NewStayer);
            await h.WallService.UpdateHoldAsync(hold.Id, new HoldEdit { X = hold.X + 0.01, Y = hold.Y, Radius = hold.Radius });
        }

        await h.WallService.RestoreBouldersForUnchangedHoldAsync(s.NewStayer);

        await using var db = h.CreateContext();
        var boulder = await db.Boulders.SingleAsync(b => b.Id == s.BoulderId);
        Assert.True(boulder.IsHistoric || boulder.NeedsReview, "back on the wall without a review, one hold short");
    }
}
