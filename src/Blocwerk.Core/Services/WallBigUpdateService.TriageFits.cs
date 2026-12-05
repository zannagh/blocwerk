// <copyright file="WallBigUpdateService.TriageFits.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.ScanCarry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The detections the triage dropped as inside an old hold the matcher found no twin for, but which fit that hold by place,
/// size and colour (<see cref="TriageFit"/>). Off boulders, when the old photo also shows the same there, the old hold is
/// carried onto the detection, as for a twin the matcher found. On a hold that boulders use, nothing is linked, whatever the
/// old photo says (a person decides on the card): the old hold stays as it was, the detection is kept, and the look-over
/// asks whether it is the hold found again (a <see cref="ScanProposal"/>, <see cref="ScanReason.FitsKeptHold"/>).
/// </summary>
public partial class WallBigUpdateService
{
    /// <summary>
    /// Takes the triage's fits into the session (<see cref="TriageFitSelection"/>). A linked detection is the old hold's
    /// twin from then on, so it leaves the centre's new holds too: relocation must not offer it as another lost hold's
    /// moved-to spot, nor the full review list it as new. Returns the ones asked about.
    /// </summary>
    private static async Task<List<ScanProposal>> AdoptFitsAsync(
        BlocwerkDbContext db,
        NewHoldTriageOutcome triage,
        List<CarryoverProposal> carryover,
        List<Guid> removedCandidates,
        List<Guid> newCenter,
        LookOutcome looks)
    {
        var fits = TriageFitSelection.Select(
            triage.Fits.Select(f => f.Fit),
            removedCandidates.ToHashSet(),
            carryover.Select(p => p.NewHoldId).ToHashSet(),
            looks.Findings.Select(f => f.OldHoldId).ToHashSet());
        if (fits.Count == 0)
        {
            return [];
        }

        var oldIds = fits.Select(f => f.OldHoldId).ToList();
        var onBoulders = (await db.BoulderHolds.AsNoTracking()
                .Where(bh => oldIds.Contains(bh.HoldId) && !bh.Boulder.IsHistoric)
                .Select(bh => bh.HoldId)
                .ToListAsync())
            .ToHashSet();
        var asked = new List<ScanProposal>();
        foreach (var fit in fits)
        {
            if (onBoulders.Contains(fit.OldHoldId))
            {
                triage.Discards.Remove(fit.DetectionId);
                asked.Add(new ScanProposal(fit.OldHoldId, fit.DetectionId, ScanReason.FitsKeptHold, fit.Score));
                continue;
            }

            if (!fit.LooksSame)
            {
                continue;
            }

            triage.Discards.Remove(fit.DetectionId);
            carryover.Add(new CarryoverProposal(fit.OldHoldId, fit.DetectionId, fit.Score!.Value, ResidualPx: 0));
            removedCandidates.Remove(fit.OldHoldId);
            newCenter.Remove(fit.DetectionId);
            looks.NotFoundAgain.Remove(fit.OldHoldId);
        }

        return asked;
    }
}
