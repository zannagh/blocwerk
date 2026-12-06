// <copyright file="UpdateReviewBuilder.Overlaps.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Refresh.Review;

/// <summary>
/// The sections know about each other: an unanswered item another question already covers is not asked again. A hold the
/// same-spot rule keeps without a question is not asked as not found. An open "may have moved" suggestion asks about its
/// old hold and its detection together, so neither is asked on its own until it is answered; dismissed, both are asked
/// again. An item someone already answered is always shown, so its answer can still be read and changed.
/// </summary>
internal static partial class UpdateReviewBuilder
{
    private static bool AskedElsewhere(UpdateReviewFacts facts, ReviewItem item)
    {
        if (item.Answer is not null)
        {
            return false;
        }

        return item.Group switch
        {
            ReviewGroup.NotFound => item.OldHoldId is { } old
                && (facts.SeenAtSpot?.Contains(old) == true || PendingRelocations(facts).Any(r => r.OldHoldId == old)),
            ReviewGroup.NewHold or ReviewGroup.LeftOut => item.StagedHoldId is { } detection
                && PendingRelocations(facts).Any(r => r.NewHoldId == detection),
            _ => false,
        };
    }

    private static IEnumerable<Services.RelocationSuggestion> PendingRelocations(UpdateReviewFacts facts) =>
        facts.Relocations.Where(r => r.Status == RelocationProposalStatus.Pending);
}
