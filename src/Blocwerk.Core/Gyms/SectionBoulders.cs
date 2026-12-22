// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>Taking a boulder of a section down, and who may change it or bring it back.</summary>
internal static class SectionBoulders
{
    /// <summary>
    /// Archives a reported boulder, as others logged there, and marks it as taken down: also one that is archived already, which
    /// everybody could still read. Does nothing for one that is gone or on a wall.
    /// </summary>
    /// <param name="db">A context that may write in the section; the caller has checked who asks.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="by">Whose queue it was. The gym does not weaken what an app admin decided.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    public static async Task TakeDownAsync(BlocwerkDbContext db, Guid boulderId, BoulderTakeDown by, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        var boulder = await db.Boulders.IgnoreQueryFilters().FirstOrDefaultAsync(
            b => b.Id == boulderId && db.Walls.IgnoreQueryFilters().Any(w => w.Id == b.WallId && w.Kind == WallKind.Section), ct);
        if (boulder is null)
        {
            return;
        }

        Mark(boulder, by);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>Archives the boulder and marks it. The caller saves.</summary>
    /// <param name="boulder">The boulder, tracked.</param>
    /// <param name="by">Who takes it down.</param>
    public static void Mark(Boulder boulder, BoulderTakeDown by)
    {
        if (!boulder.IsArchived)
        {
            boulder.IsArchived = true;
            boulder.ArchivedAt = DateTimeOffset.UtcNow;
        }

        boulder.TakenDown = boulder.TakenDown is { } before && before > by ? before : by;
    }

    /// <summary>
    /// Whether somebody may change or archive the boulder. Whoever added it only while it stands and the gym lets them add
    /// boulders, and never once it was taken down, not even with a role in the gym.
    /// </summary>
    /// <param name="boulder">The boulder.</param>
    /// <param name="own">Whether they added it.</param>
    /// <param name="runsGym">Whether they run the gym.</param>
    /// <param name="mayAdd">Whether they may add boulders there.</param>
    /// <returns>Whether they may.</returns>
    public static bool MayChange(Boulder boulder, bool own, bool runsGym, bool mayAdd) =>
        boulder.TakenDown is null ? runsGym || (own && mayAdd && !boulder.IsArchived) : runsGym && !own;

    /// <summary>Whether somebody may bring the archived boulder back. Nobody does with their own once it was taken down.</summary>
    /// <param name="boulder">The boulder.</param>
    /// <param name="own">Whether they added it.</param>
    /// <param name="runsGym">Whether they run the gym.</param>
    /// <param name="appAdmin">Whether they are an app admin.</param>
    /// <returns>Whether they may.</returns>
    public static bool MayBringBack(Boulder boulder, bool own, bool runsGym, bool appAdmin) => boulder.TakenDown switch
    {
        null => runsGym,
        BoulderTakeDown.ByGym => (runsGym || appAdmin) && !own,
        _ => appAdmin && !own,
    };
}
