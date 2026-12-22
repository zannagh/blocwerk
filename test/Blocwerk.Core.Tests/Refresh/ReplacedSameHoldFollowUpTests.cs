// <copyright file="ReplacedSameHoldFollowUpTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// What follows a "same hold" answer: "Remove" removes the old hold and frees the detection, a detection on a neighbour
/// photo gets its own decision back there, and a "moved here" suggestion cannot claim the paired detection.
/// </summary>
public class ReplacedSameHoldFollowUpTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemoveAfterSameHold_RemovesTheOldHold_AndGivesTheDetectionItsOwnDecisionBack(bool triageLeftItOut)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var (view, card, detection) = await ReplacedSameHoldUndoTests.ReplacedCardAsync(h, s);
        if (triageLeftItOut)
        {
            await using var db = h.CreateContext();
            (await db.Holds.SingleAsync(x => x.Id == detection)).DiscardReason = nameof(NewHoldDiscardReason.SeenOnNeighbourPanel);
            await db.SaveChangesAsync();
        }

        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.SameHold);
        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.Remove);

        await using var check = h.CreateContext();
        var answered = await check.WallUpdateExceptions.SingleAsync(e => e.Id == card);
        Assert.Equal(UpdateExceptionStatus.Removed, answered.Status);
        var carry = await check.WallUpdateHoldDecisions.SingleAsync(d =>
            d.Kind == WallUpdateHoldDecisionKind.Carry && d.HoldId == answered.OldHoldId);
        Assert.Equal((CarryKind.Removed, (Guid?)null, true), (carry.CarryKind, carry.PairedHoldId, carry.Confirmed));
        var own = await check.WallUpdateHoldDecisions.SingleAsync(d => d.Kind == WallUpdateHoldDecisionKind.NewCentreHold && d.HoldId == detection);
        Assert.Equal(triageLeftItOut, own.Discarded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UndoAfterSameHold_OnANeighbourDetection_RestoresItsRemovalThere(bool triageLeftItOut)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var (view, card, detection) = await ReplacedSameHoldUndoTests.ReplacedCardAsync(h, s);
        var panelId = await MoveToNeighbourAsync(h, detection, triageLeftItOut);
        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.SameHold);
        if (!triageLeftItOut)
        {
            // A removal left over for a detection that should be kept: the restore takes it away.
            await using var db = h.CreateContext();
            var sessionId = (await db.WallUpdateExceptions.SingleAsync(e => e.Id == card)).SessionId;
            db.WallUpdateNeighbourDecisions.Add(new WallUpdateNeighbourDecision
            {
                SessionId = sessionId, Kind = WallUpdateNeighbourDecisionKind.Removed, PanelId = panelId, HoldId = detection,
            });
            await db.SaveChangesAsync();
        }

        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.Undo);

        await using var check = h.CreateContext();
        var removals = await check.WallUpdateNeighbourDecisions
            .Where(d => d.Kind == WallUpdateNeighbourDecisionKind.Removed && d.HoldId == detection)
            .ToListAsync();
        Assert.Equal(triageLeftItOut ? [panelId] : [], removals.Select(d => d.PanelId));
    }

    [Theory]
    [InlineData(RelocationDecision.Moved)]
    [InlineData(RelocationDecision.SameHold)]
    public async Task AfterSameHold_ARelocationOfAnotherOldHoldOntoTheDetection_IsRefused(RelocationDecision decision)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        var (view, card, detection) = await ReplacedSameHoldUndoTests.ReplacedCardAsync(h, s);
        await s.Service.DecideCheckAsync(view.Id, card, UpdateExceptionAnswer.SameHold);
        var proposal = await ProposeOntoAsync(h, card, detection);

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => WallUpdateSessionFixture.Sessions(h).DecideRelocationAsync(h.WallId, proposal.Id, decision));

        Assert.Contains("already carried onto that new hold", refused.Message);
        await using var check = h.CreateContext();
        var claims = await check.WallUpdateHoldDecisions
            .Where(d => d.Kind == WallUpdateHoldDecisionKind.Carry && d.PairedHoldId == detection)
            .ToListAsync();
        Assert.NotEqual(proposal.OldHoldId, Assert.Single(claims).HoldId);
    }

    private static async Task<Guid> MoveToNeighbourAsync(WallTestHarness h, Guid detection, bool triageLeftItOut)
    {
        await using var db = h.CreateContext();
        var panel = new WallPanel { WallId = h.WallId, Col = 1, Row = 0 };
        db.WallPanels.Add(panel);
        var hold = await db.Holds.SingleAsync(x => x.Id == detection);
        hold.WallPanelId = panel.Id;
        hold.DiscardReason = triageLeftItOut ? nameof(NewHoldDiscardReason.SeenOnNeighbourPanel) : null;
        await db.SaveChangesAsync();
        return panel.Id;
    }

    /// <summary>A "moved here" suggestion of an old hold other than the card's onto the card's detection.</summary>
    private static async Task<WallUpdateRelocationProposal> ProposeOntoAsync(WallTestHarness h, Guid card, Guid detection)
    {
        await using var db = h.CreateContext();
        var answered = await db.WallUpdateExceptions.SingleAsync(e => e.Id == card);
        var other = await db.WallUpdateHoldDecisions.FirstAsync(d =>
            d.SessionId == answered.SessionId && d.Kind == WallUpdateHoldDecisionKind.Carry && d.HoldId != answered.OldHoldId);
        var proposal = new WallUpdateRelocationProposal { SessionId = answered.SessionId, OldHoldId = other.HoldId, NewHoldId = detection };
        db.WallUpdateRelocationProposals.Add(proposal);
        await db.SaveChangesAsync();
        return proposal;
    }
}
