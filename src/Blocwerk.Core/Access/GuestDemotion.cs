// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// What goes with making a member a read-only guest, in the role change's own save: they leave the tablet's picker
/// (consent and PIN), an open session on the wall ends, and the invite link is replaced, since they may hold the old one
/// and whoever opens it joins as a full member. Lifting the role restores none of it.
/// </summary>
internal static class GuestDemotion
{
    public static async Task ApplyAsync(BlocwerkDbContext db, Wall wall, WallMember membership)
    {
        membership.KioskConsentedAt = null;
        membership.KioskPinHash = null;
        membership.KioskPinLength = 0;

        // Past the filters: a hidden account's session ends too.
        var open = await db.ClimbingSessions
            .IgnoreQueryFilters()
            .Where(s => s.WallId == wall.Id && s.UserId == membership.UserId && s.EndedAt == null)
            .ToListAsync();
        var now = DateTimeOffset.UtcNow;
        foreach (var session in open)
        {
            await SessionClosing.CloseForLostWallAsync(db, session, now);
        }

        if (wall.JoinToken is not null)
        {
            wall.JoinToken = Services.WallTokens.Create();
        }
    }
}
