// <copyright file="UpdateDiagnosticsCollector.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Refresh.Diagnostics;

/// <summary>
/// Gathers <see cref="UpdateDiagnostics"/> at the end of a matching, while the look check's scores are still in memory
/// (they are not kept in the session otherwise). Reads only; changes nothing it is given.
/// </summary>
internal static class UpdateDiagnosticsCollector
{
    /// <summary>What the matching of one session weighed.</summary>
    /// <param name="facts">The matching's results.</param>
    /// <param name="options">The hold-move thresholds in force.</param>
    /// <returns>The diagnostics, without decisions (<see cref="UpdateDiagnosticsWriter"/> adds them).</returns>
    public static UpdateDiagnostics Collect(UpdateDiagnosticsFacts facts, HoldMoveOptions options)
    {
        var kept = facts.Carryover.Select(p => (p.OldHoldId, p.NewHoldId)).ToHashSet();
        var noTwin = facts.RemovedCandidates.ToHashSet();
        var judged = facts.Looks.Pairs.ToLookup(p => p.Pair.OldHoldId);
        var proposed = facts.Carryover.ToLookup(p => p.OldHoldId);
        var nearest = facts.Looks.Nearest.GroupBy(n => n.OldHoldId).ToDictionary(g => g.Key, g => g.MinBy(n => n.DistancePx)!);
        var pairedWith = facts.Carryover.GroupBy(p => p.NewHoldId).ToDictionary(g => g.Key, g => g.Select(p => p.OldHoldId).ToHashSet());
        var holds = facts.OldHolds
            .Select(h => new OldHoldDiagnostics(
                h.Id,
                h.WallPanelId,
                h.Name,
                Candidates(judged[h.Id], proposed[h.Id], kept),
                facts.Looks.Spots.Where(s => s.OldHoldId == h.Id).Select(s => s.Score).FirstOrDefault(s => s is not null),
                facts.Looks.NotFoundAgain.TryGetValue(h.Id, out var outcome) ? outcome.ToString() : null,
                noTwin.Contains(h.Id))
            {
                NearestDetection = nearest.TryGetValue(h.Id, out var n) ? Nearest(n, facts.Discards, pairedWith) : null,
            })
            .ToList();
        var discards = facts.Discards
            .OrderBy(d => d.Key)
            .Select(d => new DiscardDiagnostics(d.Key, d.Value.ToString()))
            .ToList();
        return new UpdateDiagnostics(
            facts.WallId, facts.StagedGeneration, facts.AutoMatchStatus.ToString(), facts.UnalignedPanelIds.OrderBy(id => id).ToList(),
            Thresholds(options), holds, discards);
    }

    /// <summary>As <see cref="Collect"/>, but never throws: diagnostics must not fail an update.</summary>
    /// <param name="facts">The matching's results.</param>
    /// <param name="options">The hold-move thresholds in force.</param>
    /// <param name="logger">Where a failure is reported.</param>
    /// <returns>The diagnostics, or null when they could not be gathered.</returns>
    public static UpdateDiagnostics? TryCollect(UpdateDiagnosticsFacts facts, HoldMoveOptions options, ILogger logger)
    {
        try
        {
            return Collect(facts, options);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Update diagnostics of wall {WallId} could not be gathered; the update goes on without them", facts.WallId);
            return null;
        }
    }

    /// <summary>The thresholds the look check, the triage and the quick review apply.</summary>
    /// <param name="options">The hold-move thresholds in force.</param>
    /// <returns>The thresholds by name.</returns>
    public static IReadOnlyDictionary<string, double> Thresholds(HoldMoveOptions options) => new SortedDictionary<string, double>
    {
        ["look.sameLookMinScore"] = options.SameLookMinScore,
        ["look.replacedBelowScore"] = options.ReplacedBelowScore,
        ["look.goneMaxScore"] = options.GoneMaxScore,
        ["fingerprint.similarityMin"] = options.SimilarityMin,
        ["fingerprint.sizeTolerance"] = options.SizeTolerance,
        ["triage.sameAsOldScore"] = NewHoldTriage.SameAsOldScore,
        ["triage.confidentDetection"] = NewHoldTriage.ConfidentDetection,
        ["triage.sameHoldSizeFactor"] = NewHoldTriage.SameHoldSizeFactor,
        ["triage.markerGrowth"] = NewHoldTriage.MarkerGrowth,
        ["triage.outsideMargin"] = NewHoldTriage.OutsideMargin,
        ["quick.overlapThreshold"] = QuickUpdateDefaults.OverlapThreshold,
        ["scan.minConfidence"] = ScanCarry.ScanObjections.MinConfidence,
        ["scan.maxColour"] = ScanCarry.ScanObjections.MaxColour,
        ["scan.farMm"] = ScanCarry.ScanObjections.FarMm,
        ["scan.atSpotMm"] = ScanCarry.ScanObjections.AtSpotMm,
        ["scan.maxSizeRatio"] = ScanCarry.ScanObjections.MaxSizeRatio,
        ["scan.maxApartMm"] = ScanCarry.ScanObjections.MaxApartMm,
    };

    /// <summary>
    /// The nearest detection with what became of it: left out (and why), the hold's own pair (the same-spot rule's link),
    /// paired with another old hold, or not paired.
    /// </summary>
    private static NearestDetectionDiagnostics Nearest(
        NearestDetection n, IReadOnlyDictionary<Guid, NewHoldDiscardReason> discards, IReadOnlyDictionary<Guid, HashSet<Guid>> pairedWith) =>
        new(
            n.DetectionId,
            n.DistancePx,
            n.OldRadiusPx,
            discards.TryGetValue(n.DetectionId, out var reason) ? reason.ToString()
            : pairedWith.GetValueOrDefault(n.DetectionId) is { } owners && owners.Any(o => o != n.OldHoldId) ? NearestDetectionStatus.PairedWithAnother
            : pairedWith.ContainsKey(n.DetectionId) ? NearestDetectionStatus.OwnPair
            : NearestDetectionStatus.NotPaired);

    private static List<CandidateDiagnostics> Candidates(
        IEnumerable<JudgedPair> judged, IEnumerable<CarryoverProposal> proposed, HashSet<(Guid Old, Guid New)> kept)
    {
        var byNew = new Dictionary<Guid, CandidateDiagnostics>();
        foreach (var pair in judged)
        {
            var p = pair.Pair;
            byNew[p.NewHoldId] = new CandidateDiagnostics(
                p.NewHoldId, p.Confidence, p.ResidualPx, p.Unsure, pair.Score, pair.SameKind, pair.Look?.ToString(), pair.Mispaired,
                kept.Contains((p.OldHoldId, p.NewHoldId)));
        }

        // A pair the look check did not see (an unaligned panel, the hand-placed merge after it) is listed without scores.
        foreach (var p in proposed.Where(p => !byNew.ContainsKey(p.NewHoldId)))
        {
            byNew[p.NewHoldId] = new CandidateDiagnostics(p.NewHoldId, p.Confidence, p.ResidualPx, p.Unsure, null, null, null, false, true);
        }

        return byNew.Values.OrderByDescending(c => c.Kept).ThenByDescending(c => c.Confidence).ToList();
    }
}
