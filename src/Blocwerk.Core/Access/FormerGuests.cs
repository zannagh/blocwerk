// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// Keeps the guest role over a membership's end (<see cref="WallFormerGuest"/>). Both methods only track the change:
/// it saves with the ending, the join or the merge that calls them.
/// </summary>
internal static class FormerGuests
{
    /// <summary>For an ending membership: remembers it when the person was a guest.</summary>
    public static async Task RememberAsync(BlocwerkDbContext db, WallMember ending, CancellationToken ct)
    {
        if (ending.Role == WallRole.Guest
            && await db.WallFormerGuests.FindAsync([ending.WallId, ending.UserId], ct) is null)
        {
            db.WallFormerGuests.Add(new WallFormerGuest { WallId = ending.WallId, UserId = ending.UserId });
        }
    }

    /// <summary>The role somebody joining <paramref name="wallId"/> gets, using up the memory of a former guest.</summary>
    public static async Task<WallRole> JoiningRoleAsync(BlocwerkDbContext db, Guid wallId, Guid userId)
    {
        if (await db.WallFormerGuests.FirstOrDefaultAsync(g => g.WallId == wallId && g.UserId == userId) is not { } former)
        {
            return WallRole.Member;
        }

        db.WallFormerGuests.Remove(former);
        return WallRole.Guest;
    }

    /// <summary>For an account merge: the source's memories pass to the target, except for walls the target is on.</summary>
    public static async Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var mine = await db.WallFormerGuests.Where(g => g.UserId == sourceUserId).ToListAsync();
        foreach (var former in mine)
        {
            db.WallFormerGuests.Remove(former);
            var targetKnows = await db.WallFormerGuests.AnyAsync(g => g.WallId == former.WallId && g.UserId == targetUserId)
                              || await db.WallMembers.IgnoreQueryFilters()
                                  .AnyAsync(m => m.WallId == former.WallId && m.UserId == targetUserId);
            if (!targetKnows)
            {
                db.WallFormerGuests.Add(new WallFormerGuest { WallId = former.WallId, UserId = targetUserId });
            }
        }
    }
}
