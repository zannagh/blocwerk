// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What happens to a person's gyms and gym roles when their account is erased or merged into another.</summary>
internal static class GymAccountChanges
{
    /// <summary>
    /// The erased person's roles go. A gym they own passes to its longest-standing other admin; with none it stays with
    /// the erased account (nobody can act as it) until an app admin hands it over.
    /// </summary>
    public static async Task EraseAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        foreach (var gym in await db.Gyms.IgnoreQueryFilters().Where(g => g.OwnerId == userId).ToListAsync(ct))
        {
            var heir = await db.GymMembers.IgnoreQueryFilters()
                .Where(m => m.GymId == gym.Id && m.UserId != userId && m.Role == GymRole.Admin && m.User.DeletedAt == null)
                .OrderBy(m => m.CreatedAt).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(ct);
            gym.OwnerId = heir ?? userId;
        }

        db.GymMembers.RemoveRange(await db.GymMembers.IgnoreQueryFilters().Where(m => m.UserId == userId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The source's gyms and roles become the target's; where both hold a role in a gym the higher one stays.</summary>
    public static async Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var rows = await db.GymMembers.IgnoreQueryFilters().Where(m => m.UserId == sourceUserId || m.UserId == targetUserId).ToListAsync();
        foreach (var source in rows.Where(m => m.UserId == sourceUserId))
        {
            if (rows.FirstOrDefault(m => m.UserId == targetUserId && m.GymId == source.GymId) is { } target)
            {
                target.Role = source.Role == GymRole.Admin ? GymRole.Admin : target.Role;
            }
            else
            {
                db.GymMembers.Add(new GymMember { GymId = source.GymId, UserId = targetUserId, Role = source.Role, CreatedAt = source.CreatedAt });
            }

            db.GymMembers.Remove(source);
        }

        foreach (var gym in await db.Gyms.IgnoreQueryFilters().Where(g => g.OwnerId == sourceUserId).ToListAsync())
        {
            gym.OwnerId = targetUserId;
        }
    }
}
