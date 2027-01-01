// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>
/// What an account merge does with requests to join a public wall. A blocked request passes to the account that stays, so a
/// merge is no way out of a block; every other request is dropped (a pending one would break "one open request per account and
/// wall", and a decline is no record anybody keeps). It only tracks the changes: they save with the merge.
/// </summary>
internal static class AccessRequestMerge
{
    /// <summary>Moves the source's blocks to the target and removes the rest of the source's requests.</summary>
    public static async Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var mine = await db.WallAccessRequests.Where(r => r.UserId == sourceUserId).ToListAsync();
        var blockedAlready = (await db.WallAccessRequests.AsNoTracking()
            .Where(r => r.UserId == targetUserId && r.Status == AccessRequestStatus.Blocked)
            .Select(r => r.WallId).ToListAsync()).ToHashSet();
        foreach (var request in mine)
        {
            if (request.Status == AccessRequestStatus.Blocked && blockedAlready.Add(request.WallId))
            {
                // The account that stays was not told anything: its name is not shown for another account's request.
                (request.UserId, request.ShowsAccount) = (targetUserId, false);
            }
            else
            {
                db.WallAccessRequests.Remove(request);
            }
        }
    }
}
