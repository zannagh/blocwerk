// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// Quinn's wall with a prepared update waiting for its review, Remy as a plain member, a share link, and Quinn consented
/// to the wall's tablet.
/// </summary>
internal static class SeedUpdateReady
{
    public static void Add(BlocwerkDbContext db, Wall wall, Guid ownerId, Guid memberId)
    {
        wall.ShareToken = "browser-harness-update-ready";
        db.WallMembers.Local.Single(m => m.WallId == wall.Id && m.UserId == ownerId).KioskConsentedAt = DateTimeOffset.UtcNow;
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = memberId, Role = WallRole.Member });
        db.WallRefreshes.Add(new WallRefresh { WallId = wall.Id, CreatedByUserId = ownerId, Status = WallRefreshStatus.ReadyToApply });
    }
}
