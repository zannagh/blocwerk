// <copyright file="DiscardedDetectionDeadPhotoTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.HoldColors;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Enums.NewHoldDiscardReason;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>
/// Discarded detections of a photo that is no longer live (a backfilled update whose panel was photographed again by an
/// update that did not retire them) are neither listed nor counted, and the next promote removes them.
/// </summary>
public class DiscardedDetectionDeadPhotoTests
{
    [Fact]
    public async Task ADetectionOnADeadPhoto_IsNotListedOrCounted()
    {
        using var s = await DiscardedScenario.ApplyAsync((HoldColorScenario.YellowSpot, 0.97, UnchangedSinceOldPhoto));
        var dead = await DeadFindingAsync(s);
        var service = s.LookOver();

        var listed = await service.ListAsync(s.WallId);
        var state = (await service.GetStateAsync(s.WallId))!;

        Assert.DoesNotContain(listed, f => f.Id == dead);
        Assert.Single(listed);
        Assert.Equal((1, 1), (state.OpenFindings, state.TotalFindings));
    }

    [Fact]
    public async Task ADetectionOnADeadPhoto_DoesNotHoldBackFinish()
    {
        using var s = await DiscardedScenario.ApplyAsync((HoldColorScenario.YellowSpot, 0.97, UnchangedSinceOldPhoto));
        await DeadFindingAsync(s);
        var service = s.LookOver();
        var live = (await service.ListAsync(s.WallId)).Single();
        await service.AnswerAsync(s.WallId, live.Id, LookOverAnswer.Settle);

        await service.FinishAsync(s.WallId, leaveOpen: false);

        Assert.False((await service.GetStateAsync(s.WallId))!.Pending);
    }

    [Fact]
    public async Task TheNextPromote_RemovesDetectionsOfEveryDeadPhoto_AndKeepsItsOwn()
    {
        using var s = await DiscardedScenario.ApplyAsync((HoldColorScenario.YellowSpot, 0.97, UnchangedSinceOldPhoto));
        await DeadFindingAsync(s);

        // The next update of the first panel: its old detections go as before, the dead photo's go too, its own stay.
        var panel = await s.Colors.AddPanelAsync(0, generation: 2, staged: true);
        var again = await s.Colors.AddHoldAsync(panel, HoldColorScenario.BlueSpot, generation: 2);
        var dropped = await s.Colors.AddHoldAsync(panel, HoldColorScenario.GreenSpot, generation: 2, h => h.DiscardReason = nameof(OutsideOldPhoto));
        await s.Colors.BigUpdate().PromoteAsync(s.WallId, new BigUpdateConfirmation([], [again], [dropped], []));

        var left = Assert.Single(await s.FindingsAsync());
        Assert.Equal((2, panel, "OutsideOldPhoto"), (left.Generation, left.PanelId!.Value, left.DiscardReason));
    }

    /// <summary>A reasonless discarded detection (as the backfill brings back) on a photo an older update left behind.</summary>
    private static async Task<Guid> DeadFindingAsync(DiscardedScenario s)
    {
        // Column 1 was photographed at generation 0 and again at generation 1: the older photo is dead.
        var deadPanel = await s.Colors.AddPanelAsync(1, generation: 0);
        await s.Colors.AddPanelAsync(1, generation: 1);
        await using var db = s.Harness.CreateContext();
        var finding = new WallLookOverFinding
        {
            WallId = s.WallId, Generation = 0, Kind = LookOverFindingKind.DiscardedDetection, PanelId = deadPanel,
            X = HoldColorScenario.GreenSpot.X, Y = HoldColorScenario.GreenSpot.Y, Radius = 0.04, Confidence = 0.99,
            ShapePoints = DiscardedScenario.Outline,
        };
        db.WallLookOverFindings.Add(finding);
        await db.SaveChangesAsync();
        Assert.True(await db.WallLookOverFindings.AnyAsync(f => f.Id == finding.Id));
        return finding.Id;
    }
}
