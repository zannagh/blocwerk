// <copyright file="WallBigUpdateService.TriageFits.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.ScanCarry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The detections the triage dropped as inside an old hold the matcher found no twin for, but which look like that hold
/// found again (<see cref="TriageFit"/>). Off boulders the old hold is carried onto the detection, as for a twin the matcher
/// found. On a hold that boulders use, nothing is linked: the old hold stays as it was, the detection is kept, and the
/// look-over asks with the detection offered as the answer (a <see cref="ScanProposal"/>, <see cref="ScanReason.FitsKeptHold"/>).
/// </summary>
public partial class WallBigUpdateService
{
    /// <summary>
    /// Takes the triage's fits into the session: each old hold with exactly one fitting detection, and each detection
    /// fitting exactly one old hold, that no look finding speaks about. Returns the ones asked about.
    /// </summary>
    private static async Task<List<ScanProposal>> AdoptFitsAsync(
        BlocwerkDbContext db, NewHoldTriageOutcome triage, List<CarryoverProposal> carryover, List<Guid> removedCandidates, LookOutcome looks)
    {
        var notFound = removedCandidates.ToHashSet();
        var taken = carryover.Select(p => p.NewHoldId).ToHashSet();
        var spoken = looks.Findings.Select(f => f.OldHoldId).ToHashSet();
        var fits = triage.Fits.Select(f => f.Fit)
            .Where(f => notFound.Contains(f.OldHoldId) && !spoken.Contains(f.OldHoldId) && !taken.Contains(f.DetectionId))
            .GroupBy(f => f.OldHoldId).Where(g => g.Count() == 1).Select(g => g.Single())
            .GroupBy(f => f.DetectionId).Where(g => g.Count() == 1).Select(g => g.Single())
            .ToList();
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
            triage.Discards.Remove(fit.DetectionId);
            if (onBoulders.Contains(fit.OldHoldId))
            {
                asked.Add(new ScanProposal(fit.OldHoldId, fit.DetectionId, ScanReason.FitsKeptHold, fit.Score));
                continue;
            }

            carryover.Add(new CarryoverProposal(fit.OldHoldId, fit.DetectionId, fit.Score, ResidualPx: 0));
            removedCandidates.Remove(fit.OldHoldId);
            looks.NotFoundAgain.Remove(fit.OldHoldId);
        }

        return asked;
    }
}
