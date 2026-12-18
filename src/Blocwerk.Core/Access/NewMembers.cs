// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// The one place a person becomes a member of a wall they asked into: an invite link (<c>WallService.JoinWallAsync</c>) and an
/// approved request (<c>WallAccessRequestService</c>) both end here, so the role rule for a former guest holds on both. It
/// only tracks the new row; the caller saves it and does its own activity entry and notice.
/// </summary>
internal static class NewMembers
{
    /// <summary>Adds the membership unless <paramref name="userId"/> is on the wall already.</summary>
    /// <param name="db">A context past the membership filter.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The new member.</param>
    /// <param name="guest">True when an admin chose the read-only guest role; a former guest is a guest either way.</param>
    /// <returns>The tracked new row, or null when the person was a member already.</returns>
    public static async Task<WallMember?> AddAsync(BlocwerkDbContext db, Guid wallId, Guid userId, bool guest = false)
    {
        if (await db.WallMembers.IgnoreQueryFilters().AnyAsync(m => m.WallId == wallId && m.UserId == userId))
        {
            return null;
        }

        var role = await FormerGuests.JoiningRoleAsync(db, wallId, userId);
        var member = new WallMember { UserId = userId, WallId = wallId, Role = guest ? WallRole.Guest : role };
        db.WallMembers.Add(member);
        return member;
    }
}
