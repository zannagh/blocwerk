// <copyright file="WallUpdateSessionService.SameHoldPairs.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// A "same hold" answer on another hold at an old hold's spot: the detection it pairs must be free, and when the pair comes
/// apart again (keep, remove or undo after it) the detection gets back its own decision, as it stood before the pairing.
/// </summary>
public partial class WallUpdateSessionService
{
    /// <summary>The refusal when another old hold is already carried onto the card's detection.</summary>
    public const string SameHoldClaimed =
        "Another old hold is already carried onto that detection, so it cannot be this hold too. Take that pairing apart first.";

    /// <summary>Refuses a "same hold" onto a detection another old hold is already carried onto: no silent merge of two holds.</summary>
    private static async Task EnsureDetectionUnclaimedAsync(BlocwerkDbContext db, Guid sessionId, WallUpdateException card)
    {
        var claimed = await db.WallUpdateHoldDecisions.AnyAsync(d =>
            d.SessionId == sessionId
            && d.Kind == WallUpdateHoldDecisionKind.Carry
            && d.HoldId != card.OldHoldId
            && d.CarryKind != CarryKind.Removed
            && d.PairedHoldId == card.StagedHoldId);
        if (claimed)
        {
            throw new UserFacingException(SameHoldClaimed);
        }
    }

    /// <summary>
    /// The detection's own decision once it is no longer paired: what a person answered about it in the review (kept, or not
    /// a hold), else the triage's verdict (left out when it gave a reason, kept otherwise). The pairing removed the decision
    /// row, so it is written again from those; a left-out detection stays left out.
    /// </summary>
    private static async Task RestoreOwnDecisionAsync(BlocwerkDbContext db, Guid sessionId, Guid holdId)
    {
        var hold = await db.Holds.AsNoTracking()
            .Where(h => h.Id == holdId)
            .Select(h => new { h.WallPanelId, h.DiscardReason, OnCentre = h.WallPanel != null && h.WallPanel.Col == 0 && h.WallPanel.Row == 0 })
            .FirstOrDefaultAsync();
        if (hold is null)
        {
            return;
        }

        var said = await db.WallUpdateReviewAnswers.AsNoTracking()
            .Where(a => a.SessionId == sessionId && a.HoldId == holdId && (a.Subject == ReviewSubject.NewHold || a.Subject == ReviewSubject.LeftOut))
            .OrderByDescending(a => a.At)
            .Select(a => (ReviewAnswer?)a.Answer)
            .FirstOrDefaultAsync();
        var leftOut = said switch
        {
            ReviewAnswer.NotAHold or ReviewAnswer.LeaveOut => true,
            ReviewAnswer.KeepNew or ReviewAnswer.AddAsHold => false,
            _ => hold.DiscardReason is not null,
        };
        if (hold.OnCentre)
        {
            await SetCentreDecisionAsync(db, sessionId, holdId, leftOut);
        }
        else if (hold.WallPanelId is { } panelId)
        {
            await SetNeighbourRemovalAsync(db, sessionId, panelId, holdId, leftOut);
        }
    }

    private static async Task SetCentreDecisionAsync(BlocwerkDbContext db, Guid sessionId, Guid holdId, bool leftOut)
    {
        var row = await db.WallUpdateHoldDecisions.FirstOrDefaultAsync(d =>
            d.SessionId == sessionId && d.Kind == WallUpdateHoldDecisionKind.NewCentreHold && d.HoldId == holdId);
        if (row is null)
        {
            db.WallUpdateHoldDecisions.Add(new WallUpdateHoldDecision
            {
                SessionId = sessionId, Kind = WallUpdateHoldDecisionKind.NewCentreHold, HoldId = holdId, Discarded = leftOut,
            });
            return;
        }

        row.Discarded = leftOut;
        row.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static async Task SetNeighbourRemovalAsync(BlocwerkDbContext db, Guid sessionId, Guid panelId, Guid holdId, bool leftOut)
    {
        var removals = await db.WallUpdateNeighbourDecisions
            .Where(d => d.SessionId == sessionId && d.Kind == WallUpdateNeighbourDecisionKind.Removed && d.HoldId == holdId)
            .ToListAsync();
        if (leftOut && removals.Count == 0)
        {
            db.WallUpdateNeighbourDecisions.Add(new WallUpdateNeighbourDecision
            {
                SessionId = sessionId, Kind = WallUpdateNeighbourDecisionKind.Removed, PanelId = panelId, HoldId = holdId,
            });
        }
        else if (!leftOut)
        {
            db.WallUpdateNeighbourDecisions.RemoveRange(removals);
        }
    }
}
