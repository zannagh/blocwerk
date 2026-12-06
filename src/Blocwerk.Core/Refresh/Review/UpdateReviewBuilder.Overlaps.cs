// <copyright file="UpdateReviewBuilder.Overlaps.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Refresh.Review;

/// <summary>
/// The sections know about each other: a hold another question already covers is not asked again in a later section.
/// A "may have moved" suggestion still open asks about its old hold and its detection together, so neither is asked
/// on its own ("not found", "new", "left out") until it is answered; dismissed, both are asked again. A hand-placed hold's
/// card covers the hold, also where the other panel's photo shows it: that detection is not asked as a new or left-out
/// hold. Each item is still answered by the rows Apply reads (a hidden detection keeps its default).
/// </summary>
internal static partial class UpdateReviewBuilder
{
    /// <summary>The longest a hold's twin may lie from it on the wall when the hold is small (mm).</summary>
    private const double MinTwinMm = 30;

    /// <summary>How much larger one twin may be than the other.</summary>
    private const double MaxTwinSizeRatio = 2;

    private static IEnumerable<Guid> OldAskedElsewhere(UpdateReviewFacts facts) =>
        facts.Relocations.Where(r => r.Status == RelocationProposalStatus.Pending).Select(r => r.OldHoldId);

    private static IEnumerable<Guid> StagedAskedElsewhere(UpdateReviewFacts facts, IReadOnlyDictionary<Guid, StagedFact> staged) =>
        facts.Relocations.Where(r => r.Status == RelocationProposalStatus.Pending).Select(r => r.NewHoldId)
            .Concat(HandPlacedTwins(facts, staged));

    /// <summary>
    /// The detections on another panel that show a hand-placed card's hold: on the same facet, within the card's
    /// detection on the wall (half its larger side, at least <see cref="MinTwinMm"/>) and of about its size (so a hold
    /// on a hand-placed volume is still asked about).
    /// </summary>
    private static IEnumerable<Guid> HandPlacedTwins(UpdateReviewFacts facts, IReadOnlyDictionary<Guid, StagedFact> staged)
    {
        var cards = facts.Cards
            .Where(c => c.Kind is UpdateExceptionKind.MatchedToHandPlaced or UpdateExceptionKind.HandPlacedAmbiguous)
            .Select(c => c.StagedHoldId is { } id ? staged.GetValueOrDefault(id) : null)
            .OfType<StagedFact>()
            .Where(Placed)
            .ToList();
        foreach (var card in cards)
        {
            var reach = Math.Max(Half(card), MinTwinMm);
            foreach (var other in facts.Staged)
            {
                if (other.PanelId != card.PanelId && Placed(other) && other.FacetId == card.FacetId
                    && Distance(card, other) <= reach && AboutTheSameSize(card, other))
                {
                    yield return other.Id;
                }
            }
        }
    }

    private static bool Placed(StagedFact h) => h is { FacetId: not null, PlaneAMm: not null, PlaneBMm: not null };

    private static double Half(StagedFact h) => Math.Max(h.WidthMm ?? 0, h.HeightMm ?? 0) / 2;

    private static double Distance(StagedFact a, StagedFact b) =>
        Math.Sqrt(Math.Pow(a.PlaneAMm!.Value - b.PlaneAMm!.Value, 2) + Math.Pow(a.PlaneBMm!.Value - b.PlaneBMm!.Value, 2));

    private static bool AboutTheSameSize(StagedFact a, StagedFact b)
    {
        var (x, y) = (Half(a), Half(b));
        return x > 0 && y > 0 && Math.Max(x, y) / Math.Min(x, y) <= MaxTwinSizeRatio;
    }
}
