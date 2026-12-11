// <copyright file="ReplacedSameHoldUndoTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.HoldLookFixture;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// "Same hold" pairs only a free detection (never two old holds onto one), and whatever answer follows it gives the
/// detection back its own decision: a detection the triage left out stays left out, it is not re-added as a new hold.
/// </summary>
public class ReplacedSameHoldUndoTests
{
    [Theory]
    [InlineData(UpdateExceptionAnswer.Undo)]
    [InlineData(UpdateExceptionAnswer.Keep)]
    public async Task AfterSameHold_AnyOtherAnswer_GivesALeftOutDetectionItsOwnDecisionBack(UpdateExceptionAnswer next)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var (view, card, detection) = await ReplacedCardAsync(h, s);
        await using (var db = h.CreateContext())
        {
            // The triage had left the other hold out (seen on the neighbouring photo).
            (await db.Holds.SingleAsync(x => x.Id == detection)).DiscardReason = nameof(NewHoldDiscardReason.SeenOnNeighbourPanel);
            await db.SaveChangesAsync();
        }

        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.SameHold);
        await s.Service.DecideCheckAsync(view.Id, card, next);

        await using var check = h.CreateContext();
        var own = await check.WallUpdateHoldDecisions.SingleAsync(d => d.Kind == WallUpdateHoldDecisionKind.NewCentreHold && d.HoldId == detection);
        Assert.True(own.Discarded);
    }

    [Fact]
    public async Task AfterSameHold_ADetectionTheTriageKept_IsKeptAgain()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var (view, card, detection) = await ReplacedCardAsync(h, s);
        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.SameHold);
        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.Undo);

        await using var check = h.CreateContext();
        var own = await check.WallUpdateHoldDecisions.SingleAsync(d => d.Kind == WallUpdateHoldDecisionKind.NewCentreHold && d.HoldId == detection);
        Assert.False(own.Discarded);
    }

    [Fact]
    public async Task AfterSameHold_TheRestoredDecision_IsStampedWhenItWasWritten()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var (view, card, detection) = await ReplacedCardAsync(h, s);
        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.SameHold);
        var old = DateTimeOffset.UtcNow.AddDays(-1);
        await using (var db = h.CreateContext())
        {
            // A decision row for the detection that already exists, written a day ago: the restore updates it in place.
            var sessionId = (await db.WallUpdateExceptions.SingleAsync(e => e.Id == card)).SessionId;
            var row = await db.WallUpdateHoldDecisions.SingleOrDefaultAsync(d =>
                d.SessionId == sessionId && d.Kind == WallUpdateHoldDecisionKind.NewCentreHold && d.HoldId == detection);
            if (row is null)
            {
                row = new Core.Entities.WallUpdateHoldDecision { SessionId = sessionId, Kind = WallUpdateHoldDecisionKind.NewCentreHold, HoldId = detection };
                db.WallUpdateHoldDecisions.Add(row);
            }

            (row.Discarded, row.UpdatedAt) = (true, old);
            await db.SaveChangesAsync();
        }

        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.Undo);

        await using var check = h.CreateContext();
        var own = await check.WallUpdateHoldDecisions.SingleAsync(d => d.Kind == WallUpdateHoldDecisionKind.NewCentreHold && d.HoldId == detection);
        Assert.False(own.Discarded);
        Assert.True(own.UpdatedAt > old.AddHours(1));
    }

    [Fact]
    public async Task SameHold_OntoADetectionAnotherOldHoldIsCarriedOnto_IsRefused()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var (view, card, detection) = await ReplacedCardAsync(h, s);
        await using (var db = h.CreateContext())
        {
            // Another old hold (an anchor) is already carried onto the card's detection.
            var cardRow = await db.WallUpdateExceptions.SingleAsync(e => e.Id == card);
            var other = await db.WallUpdateHoldDecisions.FirstAsync(d =>
                d.SessionId == cardRow.SessionId && d.Kind == WallUpdateHoldDecisionKind.Carry && d.HoldId != cardRow.OldHoldId);
            (other.CarryKind, other.PairedHoldId) = (CarryKind.Carried, detection);
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAnyAsync<Exception>(() => s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.SameHold));
        Assert.Contains("already carried onto that detection", refused.Message);
    }

    internal static async Task<(Core.Refresh.WallRefreshView View, Guid Card, Guid Detection)> ReplacedCardAsync(WallTestHarness h, RefreshScenario s)
    {
        var probe = new ScriptedPresenceProbe();
        await WallRefreshNotFoundTests.ArrangeAsync(h, s, probe, targetDetected: true);
        probe.Set(TargetX, TargetY, 0.1);
        var view = await s.PrepareAsync();
        var check = Assert.Single(await s.Service.GetChecksAsync(view.Id));
        await using var db = h.CreateContext();
        var detection = (await db.WallUpdateExceptions.SingleAsync(e => e.Id == check.Id)).StagedHoldId!.Value;
        return (view, check.Id, detection);
    }
}
