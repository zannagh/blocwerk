// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.HoldMoves;

/// <summary>Which kind of change a hold is, and how it is said. No page code, so every client can follow the same rules.</summary>
public static class HoldChanges
{
    /// <summary>The kind of one hold.</summary>
    /// <param name="hold">The hold.</param>
    /// <param name="isNew">It has no predecessor on a wall that has a history.</param>
    /// <param name="move">What was measured when it was carried, if anything was.</param>
    /// <returns>
    /// The kind, or null for a hold that stayed as it was. A new hold is never also changed: there is nothing to compare it
    /// with. A verdict "not changed" takes the review mark off the hold, and with it both moved and changed.
    /// </returns>
    public static HoldChangeKind? KindOf(Hold hold, bool isNew, CarriedMove? move)
    {
        if (hold.KeptUnconfirmedGeneration is not null)
        {
            return HoldChangeKind.NotFound;
        }

        if (isNew)
        {
            return HoldChangeKind.New;
        }

        if (!hold.NeedsReview)
        {
            return null;
        }

        return move is { IsMove: true } ? HoldChangeKind.Moved : HoldChangeKind.Changed;
    }

    /// <summary>One line about a hold of this kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="move">The measured move, for <see cref="HoldChangeKind.Moved"/>.</param>
    /// <returns>For example "Moved 6 cm", "Possibly moved about 30 cm" or "Not found by the last update".</returns>
    public static string Describe(HoldChangeKind kind, CarriedMove? move = null) => kind switch
    {
        HoldChangeKind.New => "New since the last update",
        HoldChangeKind.Moved when move is { Outcome: HoldMoveOutcome.Possible } => Sentence(HoldMovePolicy.PossiblyMoved(move.DistanceMm)),
        HoldChangeKind.Moved when move is not null => Sentence(HoldMovePolicy.How(move.DistanceMm, move.RotationDeg)),
        HoldChangeKind.Moved => "Moved",
        HoldChangeKind.Changed => "Marked as changed",
        _ => "Not found by the last update",
    };

    private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
