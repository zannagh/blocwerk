// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>What the joined account shows of itself when one of the two answered "nothing".</summary>
public partial class AccountMergeService
{
    /// <summary>
    /// "Nothing" on either account holds for the surviving one, also over a name it shares: the comments of who objected
    /// would stand under a name otherwise. Read after the rows are locked, as the session's end.
    /// </summary>
    private static async Task KeepHiddenAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var both = db.Users.Where(u => u.Id == sourceUserId || u.Id == targetUserId);
        var target = db.Users.Where(u => u.Id == targetUserId);
        if (await both.AnyAsync(u => u.HiddenOnPublicWalls))
        {
            await target.ExecuteUpdateAsync(s => s
                .SetProperty(u => u.HiddenOnPublicWalls, true)
                .SetProperty(u => u.SharedInfoBefore, u => u.SharedInfoBefore || u.SharesInfoOnPublicWalls)
                .SetProperty(u => u.SharesInfoOnPublicWalls, false));
        }

        if (await both.AnyAsync(u => u.HiddenInGyms))
        {
            await target.ExecuteUpdateAsync(s => s
                .SetProperty(u => u.HiddenInGyms, true)
                .SetProperty(u => u.SharedInfoInGymsBefore, u => u.SharedInfoInGymsBefore || u.SharesInfoInGyms)
                .SetProperty(u => u.SharesInfoInGyms, false));
        }
    }
}
