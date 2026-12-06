// <copyright file="BouldersChangingTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// "Boulders affected" counts only boulders Apply acts on: a removed hold, or a move or not-found verdict that marks the
/// boulder. A kept (still there) hold, a hold that stayed and an unconfirmed move do not count, nor do historic or
/// archived boulders.
/// </summary>
public class BouldersChangingTests
{
    private static readonly HoldMoveMeasure Measure = new(40, HoldMoveSource.TwoD, null);

    [Theory]
    [InlineData(HoldMoveOutcome.Stayed, false)]
    [InlineData(HoldMoveOutcome.Suspected, false)]
    [InlineData(HoldMoveOutcome.Kept, true)]
    [InlineData(HoldMoveOutcome.Removed, true)]
    [InlineData(HoldMoveOutcome.Possible, true)]
    public void AMove_CountsOnlyWhenItActsOnTheBoulders(HoldMoveOutcome outcome, bool counts)
    {
        var old = Guid.NewGuid();
        var plan = new HoldMovePlan([new PlannedMove(old, Guid.NewGuid(), Measure, outcome)]);

        Assert.Equal(counts, BouldersChanging.HoldIds(Quick(), plan).Contains(old));
    }

    [Fact]
    public void AHoldKeptInPlace_IsNotCounted_ARemovedOne_AndANotFoundVerdictAre()
    {
        var (kept, removed, notFound, replaced) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var quick = Quick(new CarryoverDecision(kept, CarryKind.Carried, null, Confirmed: true), new CarryoverDecision(removed, CarryKind.Removed, null));
        var plan = new HoldMovePlan([], new Dictionary<Guid, HoldMoveOutcome> { [notFound] = HoldMoveOutcome.NotFound, [replaced] = HoldMoveOutcome.Replaced });

        Assert.Equal(new[] { removed, notFound, replaced }.Order(), BouldersChanging.HoldIds(quick, plan).Order());
    }

    [Fact]
    public async Task HistoricAndArchivedBoulders_AreNotCounted()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        foreach (var (historic, archived) in new[] { (false, false), (true, false), (true, true) })
        {
            var b = await h.BoulderService.CreateBoulderAsync(h.WallId, $"B {historic} {archived}", null, [new BoulderHoldInput(holds[0].Id)]);
            await using var db = h.CreateContext();
            var row = await db.Boulders.FindAsync(b.Id);
            (row!.IsHistoric, row.IsArchived) = (historic, archived);
            await db.SaveChangesAsync();
        }

        await using var read = h.CreateContext();
        Assert.Equal(1, await BouldersChanging.CountAsync(read, new HashSet<Guid> { holds[0].Id }, default));
        Assert.Equal(0, await BouldersChanging.CountAsync(read, new HashSet<Guid>(), default));
    }

    private static QuickDecisions Quick(params CarryoverDecision[] carry) => new(carry, [], [], [], 0);
}
