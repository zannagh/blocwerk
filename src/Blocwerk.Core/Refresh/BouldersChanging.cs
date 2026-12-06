// <copyright file="BouldersChanging.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Refresh;

/// <summary>
/// The update summary's "boulders affected": the live boulders whose holds really change. Only what Apply acts on
/// counts, as <see cref="HoldMovePolicy.Flags"/> defines it: a hold removed, or a move or not-found verdict that marks
/// the boulder or takes the hold off it. A hold kept in place, a hold that stayed, and a move nobody confirmed
/// (suspected) leave the boulder as it is.
/// </summary>
internal static class BouldersChanging
{
    /// <summary>The old holds Apply acts on for the boulders that use them.</summary>
    /// <param name="quick">The decisions Apply carries out.</param>
    /// <param name="plan">The measured moves and the not-found verdicts.</param>
    /// <returns>The old hold ids.</returns>
    public static IReadOnlySet<Guid> HoldIds(QuickDecisions quick, HoldMovePlan? plan) =>
        quick.Carryover.Where(d => d.Kind == CarryKind.Removed).Select(d => d.OldHoldId)
            .Concat(plan?.Moves.Where(m => HoldMovePolicy.Flags(m.Outcome)).Select(m => m.OldHoldId) ?? [])
            .Concat(plan?.NotFound?.Where(n => HoldMovePolicy.Flags(n.Value)).Select(n => n.Key) ?? [])
            .ToHashSet();

    /// <summary>The live boulders (not historic, not archived) that use one of <paramref name="holds"/>.</summary>
    /// <param name="db">The context.</param>
    /// <param name="holds">The old holds Apply acts on.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many boulders.</returns>
    public static async Task<int> CountAsync(BlocwerkDbContext db, IReadOnlySet<Guid> holds, CancellationToken ct)
    {
        if (holds.Count == 0)
        {
            return 0;
        }

        return await db.BoulderHolds.AsNoTracking()
            .Where(bh => holds.Contains(bh.HoldId) && !bh.Boulder.IsArchived && !bh.Boulder.IsHistoric)
            .Select(bh => bh.BoulderId)
            .Distinct()
            .CountAsync(ct);
    }
}
