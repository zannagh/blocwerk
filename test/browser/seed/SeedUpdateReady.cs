// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Browser.Seed;

/// <summary>Quinn's wall with a prepared update waiting for its review, and Remy as a plain member.</summary>
internal static class SeedUpdateReady
{
    public static void Add(BlocwerkDbContext db, Wall wall, Guid ownerId, Guid memberId)
    {
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = memberId, Role = Core.Enums.WallRole.Member });
        db.WallRefreshes.Add(new WallRefresh { WallId = wall.Id, CreatedByUserId = ownerId, Status = WallRefreshStatus.ReadyToApply });
    }
}
