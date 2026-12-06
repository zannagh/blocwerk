// <copyright file="ReplacedSameHoldTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.HoldLookFixture;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// "Same hold (chalk or colour changed)" on an "another hold is here now" card (<see cref="UpdateExceptionAnswer.SameHold"/>):
/// the old hold is carried onto the card's detection, keeps its boulder, and nothing is marked, moved or asked about after
/// Apply. "Old hold still there" keeps marking the boulder; the answer is refused on any other kind of card.
/// </summary>
public class ReplacedSameHoldTests
{
    [Fact]
    public async Task SameHold_PairsTheOldHoldWithTheDetection_AndMarksNothing()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var probe = new ScriptedPresenceProbe();
        var (target, boulder) = await WallRefreshNotFoundTests.ArrangeAsync(h, s, probe, targetDetected: true);
        probe.Set(TargetX, TargetY, 0.1);
        var view = await s.PrepareAsync();
        var check = Assert.Single(await s.Service.GetChecksAsync(view.Id));
        Assert.Equal(UpdateExceptionKind.ReplacedByOther, check.Kind);
        Guid detection;
        await using (var db = h.CreateContext())
        {
            detection = (await db.WallUpdateExceptions.SingleAsync(e => e.Id == check.Id)).StagedHoldId!.Value;
        }

        await s.Service.DecideCheckAsync(view.Id, check.Id, UpdateExceptionAnswer.SameHold);
        await s.RunQueuedAsync();

        var answered = (await s.CurrentAsync()).Summary!;
        Assert.Equal((0, 0, 0), (answered.ReplacedHolds, answered.BouldersMarkedNotFound, answered.KeptInPlace));
        Assert.Null(answered.NotFoundHolds);
        Assert.Equal(UpdateExceptionStatus.SameHold, Assert.Single(await s.Service.GetChecksAsync(view.Id)).Status);

        await s.Service.ApplyAsync(view.Id);
        await s.RunQueuedAsync();

        await using var after = h.CreateContext();
        Assert.False((await after.Boulders.SingleAsync(b => b.Id == boulder)).NeedsReview);
        Assert.Empty(await after.BoulderHoldMoves.ToListAsync());
        Assert.Equal(detection, (await after.BoulderHolds.SingleAsync(bh => bh.BoulderId == boulder)).HoldId);
        Assert.False(await after.WallLookOverFindings.AnyAsync(f => f.Kind == LookOverFindingKind.ReplacedByOther));
        Assert.False(await after.WallLookOverFindings.AnyAsync(f => f.OldHoldId == target));
    }

    [Fact]
    public async Task Keep_StillMarksTheBoulder()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var probe = new ScriptedPresenceProbe();
        var (_, boulder) = await WallRefreshNotFoundTests.ArrangeAsync(h, s, probe, targetDetected: true);
        probe.Set(TargetX, TargetY, 0.1);
        var view = await s.PrepareAsync();
        var check = Assert.Single(await s.Service.GetChecksAsync(view.Id));

        await s.Service.DecideCheckAsync(view.Id, check.Id, UpdateExceptionAnswer.Keep);
        await s.RunQueuedAsync();

        var answered = (await s.CurrentAsync()).Summary!;
        Assert.Equal((1, 1), (answered.ReplacedHolds, answered.BouldersMarkedNotFound));
        await s.Service.ApplyAsync(view.Id);
        await s.RunQueuedAsync();

        await using var db = h.CreateContext();
        Assert.True((await db.Boulders.SingleAsync(b => b.Id == boulder)).NeedsReview);
    }

    [Fact]
    public async Task SameHold_OnAnUnsureMatch_IsRefused()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var probe = new ScriptedPresenceProbe();
        await WallRefreshNotFoundTests.ArrangeAsync(h, s, probe, targetDetected: true);
        probe.Set(TargetX, TargetY, 0.4);
        var view = await s.PrepareAsync();
        var check = Assert.Single(await s.Service.GetChecksAsync(view.Id));
        Assert.Equal(UpdateExceptionKind.LowConfidenceMatch, check.Kind);

        var refused = await Assert.ThrowsAnyAsync<UserFacingException>(
            () => s.Service.DecideCheckAsync(view.Id, check.Id, UpdateExceptionAnswer.SameHold));

        Assert.Equal(WallUpdateSessionService.SameHoldRefused, refused.Message);
        Assert.Equal(UpdateExceptionStatus.Pending, Assert.Single(await s.Service.GetChecksAsync(view.Id)).Status);
    }

    [Fact]
    public void AReplacedHoldCard_OffersSameHold_AndItRoundTrips()
    {
        Assert.Equal(
            [ReviewAnswer.Keep, ReviewAnswer.SameHold, ReviewAnswer.Remove],
            ReviewAnswerSets.ForCard(UpdateExceptionKind.ReplacedByOther, removable: true));
        Assert.Equal([ReviewAnswer.Keep, ReviewAnswer.SameHold], ReviewAnswerSets.ForCard(UpdateExceptionKind.ReplacedByOther, removable: false));
        Assert.DoesNotContain(ReviewAnswer.SameHold, ReviewAnswerSets.ForCard(UpdateExceptionKind.PossiblyRemoved, removable: true));
        Assert.Equal(UpdateExceptionAnswer.SameHold, ReviewAnswerSets.ToCard(ReviewAnswer.SameHold));
        Assert.Equal(ReviewAnswer.SameHold, ReviewAnswerSets.FromCard(UpdateExceptionStatus.SameHold));
    }
}
