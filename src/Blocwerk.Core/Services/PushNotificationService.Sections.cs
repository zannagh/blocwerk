// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// How a push speaks of whoever wrote in a gym's section. It never says more than the section's page: a name only for who shares
/// their info. It never says less either: a push that is missing after a block would tell whose the made-up name is.
/// </summary>
public sealed partial class PushNotificationService
{
    private static async Task<PushNaming> NamingAsync(BlocwerkDbContext db, Guid wallId, Guid actorId)
    {
        if (!await IsSectionAsync(db, wallId) || await PublicSharingConsent.SharesAsync(db, actorId))
        {
            return PushNaming.Named;
        }

        return await db.Users.AnyAsync(u => u.Id == actorId && u.SharedInfoBefore) ? PushNaming.Silent : PushNaming.Unnamed;
    }

    // Past the wall filter, which leaves every section out.
    private static Task<bool> IsSectionAsync(BlocwerkDbContext db, Guid wallId) =>
        db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId && w.Kind == WallKind.Section);
}
