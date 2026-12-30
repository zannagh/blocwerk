// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>What stands in the way of confirming, what to know first, and a few counts for the summary.</summary>
/// <param name="Blocks">Reasons confirm is refused; empty when it may go ahead.</param>
/// <param name="Warnings">Things the owner should know; confirm still works.</param>
/// <param name="Holds">Labelled holds.</param>
/// <param name="CheckedHolds">Holds a person vouched for.</param>
/// <param name="Rejected">Proposed holds the person deleted.</param>
/// <param name="NoRoom">The one of <paramref name="Blocks"/> no answer settles: the version does not fit into the person's bytes.</param>
public sealed record TrainingConfirmCheck(
    IReadOnlyList<string> Blocks, IReadOnlyList<string> Warnings, int Holds, int CheckedHolds, int Rejected, string? NoRoom = null)
{
    public bool CanConfirm => Blocks.Count == 0;
}
