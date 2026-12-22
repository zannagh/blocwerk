// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What happens to bars from a gym when an account is erased or merged into another. The caller saves.</summary>
internal static class GymBarAccounts
{
    /// <summary>The erased person's bars go, and their name from those they set, which stay.</summary>
    public static async Task EraseAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        foreach (var bar in await db.GymBars.IgnoreQueryFilters().Where(b => b.UserId == userId || b.BarredById == userId).ToListAsync(ct))
        {
            bar.BarredById = bar.BarredById == userId ? null : bar.BarredById;
            if (bar.UserId == userId)
            {
                db.GymBars.Remove(bar);
            }
        }
    }

    /// <summary>Whoever gets a role in a gym is trusted again: a bar against them there ends, and the gym's log has it. The caller saves.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="userId">Who gets the role.</param>
    /// <param name="actorId">Who gave it, or accepted it.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the change is tracked.</returns>
    public static async Task LiftForRoleAsync(BlocwerkDbContext db, Guid gymId, Guid userId, Guid actorId, CancellationToken ct)
    {
        if (await db.GymBars.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.GymId == gymId && b.UserId == userId, ct) is { } bar)
        {
            Lift(db, bar, actorId);
        }
    }

    /// <summary>After a merge: the account's bars end in the gyms where it has a role now. Reads what the merge tracks.</summary>
    /// <param name="db">The merge's context.</param>
    /// <param name="userId">The account that stays.</param>
    public static void LiftWhereRoles(BlocwerkDbContext db, Guid userId)
    {
        var gyms = db.GymMembers.Local.Where(m => m.UserId == userId && db.Entry(m).State != EntityState.Deleted).Select(m => m.GymId).ToHashSet();
        foreach (var bar in db.GymBars.Local.Where(b => b.UserId == userId && gyms.Contains(b.GymId) && db.Entry(b).State != EntityState.Deleted).ToList())
        {
            Lift(db, bar, GhostUser.Id);
        }
    }

    private static void Lift(BlocwerkDbContext db, GymBar bar, Guid actorId)
    {
        db.GymBars.Remove(bar);
        db.GymLog.Add(new GymLogEntry { GymId = bar.GymId, ActorId = actorId, SubjectUserId = bar.UserId, Type = GymLogType.BarLifted, Details = "got a role" });
    }

    /// <summary>The stricter one wins: whoever is barred with one of the two accounts is barred afterwards.</summary>
    public static async Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var bars = await db.GymBars.IgnoreQueryFilters()
            .Where(b => b.UserId == sourceUserId || b.UserId == targetUserId || b.BarredById == sourceUserId).ToListAsync();
        foreach (var bar in bars)
        {
            bar.BarredById = bar.BarredById == sourceUserId ? targetUserId : bar.BarredById;
        }

        foreach (var source in bars.Where(b => b.UserId == sourceUserId))
        {
            db.GymBars.Remove(source);
            if (!bars.Exists(b => b.UserId == targetUserId && b.GymId == source.GymId))
            {
                db.GymBars.Add(new GymBar { GymId = source.GymId, UserId = targetUserId, BarredById = source.BarredById, FromKind = source.FromKind, CreatedAt = source.CreatedAt });
            }
        }
    }
}
