// <copyright file="WallBigUpdateService.SameSpot.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>The same-spot rule (<see cref="SameSpotRule"/>) in the matching of a scan update.</summary>
public partial class WallBigUpdateService
{
    private static readonly SameSpotOutcome NoSameSpot = new([], []);

    /// <summary>
    /// For a SCAN update only (a photo update is matched exactly as before), after the triage and its fits: a hold still seen
    /// at its spot takes the free detection there, or is kept without a question when nothing lies within its radius; a
    /// detection the triage dropped or offered, or another hold took, and a hold the triage asks about, are left to them.
    /// </summary>
    private async Task<SameSpotOutcome> ApplySameSpotAsync(
        BlocwerkDbContext db,
        Guid wallId,
        LookOutcome looks,
        List<CarryoverProposal> carryover,
        List<Guid> removedCandidates,
        List<Guid> newCenter,
        NewHoldTriageOutcome triage,
        IReadOnlyList<ScanCarry.ScanProposal> fitsAsked)
    {
        if (await ScanModelIdAsync(db, wallId) is null)
        {
            return NoSameSpot;
        }

        var settled = triage.Discards.Keys.Concat(fitsAsked.Select(f => f.NewId)).ToHashSet();
        var asked = fitsAsked.Select(f => f.OldId).ToHashSet();
        var sameSpot = SameSpotRule.Apply(looks, carryover, removedCandidates, newCenter, settled, asked);
        if (sameSpot.Linked.Count + sameSpot.Seen.Count > 0)
        {
            logger.LogInformation(
                "Wall {WallId}: the same-spot rule linked {Linked} old holds and saw {Seen} at their spot", wallId, sameSpot.Linked.Count, sameSpot.Seen.Count);
        }

        return sameSpot;
    }
}
