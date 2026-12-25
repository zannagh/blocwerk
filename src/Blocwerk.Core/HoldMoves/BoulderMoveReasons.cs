// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.HoldMoves;

/// <summary>
/// Which moved or lost holds are still a reason to look at a boulder. The one rule for the boulder page's notice and for
/// the number the companion app gets, so nobody is offered to sign a boulder off without learning that a hold moved.
/// </summary>
public static class BoulderMoveReasons
{
    /// <summary>
    /// The moves these boulders were told of at the update that put them where they are now, while they still need review.
    /// A hold not found again that somebody saw is still there (the look-over's "Still there") is no reason any more.
    /// </summary>
    /// <param name="boulders">The boulders, already limited to what the caller may see.</param>
    /// <param name="db">The context the boulders are read from.</param>
    /// <returns>The moves, one row per hold.</returns>
    public static IQueryable<BoulderHoldMove> OpenMoves(this IQueryable<Boulder> boulders, BlocwerkDbContext db) =>
        from b in boulders
        where b.NeedsReview
        from m in db.BoulderHoldMoves
        where m.BoulderId == b.Id
            && m.ToGeneration == b.Generation
            && !(m.Outcome == HoldMoveOutcome.NotFound && m.RemeasuredOutcome == HoldMoveOutcome.Stayed)
        select m;
}
