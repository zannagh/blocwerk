// <copyright file="SameSpotRule.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// An old hold the matcher found no detection for, whose spot on the new photo still looks like the hold (the look check's
/// spot score at least <see cref="MinSpotScore"/>), is not "not found":
/// <list type="bullet">
/// <item>a detection within the hold's radius of its spot (after the matcher's warp) that is free is the hold: it is carried
/// onto it;</item>
/// <item>with no detection within the radius, the hold is seen where it was: kept in place without a question;</item>
/// <item>a detection there that another old hold took (two old holds on one spot), or that the new-hold triage dropped or
/// fitted to a kept hold (its own rules for a detection inside a kept hold), is left to them: the hold is still asked.</item>
/// </list>
/// It runs after the triage, so it never pre-empts those rules. In the scan 3 rehearsal, 113 of the 177 holds without a
/// proposal scored at least 0.8, and 58 of them had no detection within their radius.
/// </summary>
internal static class SameSpotRule
{
    /// <summary>The spot score from which the hold counts as still there.</summary>
    public const double MinSpotScore = 0.8;

    /// <summary>
    /// Applies the rule: adds the links to <paramref name="carryover"/> and takes their holds out of
    /// <paramref name="removedCandidates"/> and their detections out of <paramref name="newCenter"/>.
    /// </summary>
    /// <param name="looks">The look check's spots and the nearest detection of each.</param>
    /// <param name="carryover">The pairs so far.</param>
    /// <param name="removedCandidates">The old holds without a pair.</param>
    /// <param name="newCenter">The centre's detections that are new holds so far.</param>
    /// <param name="dropped">The detections the new-hold triage left out or offered for a kept hold (asked).</param>
    /// <param name="asked">Old holds the triage already asks about (a detection fits them): one reason per hold, so left alone.</param>
    /// <returns>What the rule did.</returns>
    public static SameSpotOutcome Apply(
        LookOutcome looks,
        List<CarryoverProposal> carryover,
        List<Guid> removedCandidates,
        List<Guid> newCenter,
        IReadOnlySet<Guid> dropped,
        IReadOnlySet<Guid> asked)
    {
        var taken = carryover.Select(p => p.NewHoldId).Concat(dropped).ToHashSet();
        var paired = carryover.Select(p => p.OldHoldId).Concat(asked).ToHashSet();
        var replaced = looks.Pairs.Where(p => p.Look == HoldLook.Replaced).Select(p => p.Pair.OldHoldId).ToHashSet();
        // Each nearest detection is measured on its own panel's photo, distance and radius in that photo's pixels, and an old
        // hold belongs to one panel; picked by distance per radius all the same, so no two pixel scales are ever compared.
        var nearest = looks.Nearest.GroupBy(n => n.OldHoldId).ToDictionary(g => g.Key, g => g.MinBy(n => n.DistancePx / Math.Max(n.OldRadiusPx, 1e-9))!);
        var candidates = removedCandidates.ToHashSet();
        var linked = new List<CarryoverProposal>();
        var seen = new List<Guid>();
        foreach (var spot in looks.Spots.Where(s => s.Score >= MinSpotScore).OrderByDescending(s => s.Score).ThenBy(s => s.OldHoldId))
        {
            var id = spot.OldHoldId;
            if (!candidates.Remove(id) || paired.Contains(id) || replaced.Contains(id))
            {
                continue;
            }

            if (nearest.GetValueOrDefault(id) is not { } near || near.DistancePx > near.OldRadiusPx)
            {
                seen.Add(id);
            }
            else if (taken.Add(near.DetectionId))
            {
                linked.Add(new CarryoverProposal(id, near.DetectionId, spot.Score!.Value, near.DistancePx, SameSpot: true));
            }
        }

        var linkedOld = linked.Select(l => l.OldHoldId).ToHashSet();
        var linkedNew = linked.Select(l => l.NewHoldId).ToHashSet();
        carryover.AddRange(linked);
        removedCandidates.RemoveAll(linkedOld.Contains);
        newCenter.RemoveAll(linkedNew.Contains);
        return new SameSpotOutcome(linked, seen);
    }
}
