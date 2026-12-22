// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The first photos of a wall that has nothing yet, for example a wall whose first content is a 3D scan: there is no old
/// photo and no old hold, so nothing is matched and every hold found is new.
/// </summary>
public partial class WallBigUpdateService
{
    /// <summary>The refusal of a wall that has holds but no photo they could be compared on.</summary>
    public const string HoldsWithoutPhoto = "Wall has no live photo to carry holds over from.";

    /// <summary>Whether the wall has nothing an update could carry over: no photo of its own, no live panel and no live hold.</summary>
    private static async Task<bool> HasNothingLiveAsync(BlocwerkDbContext db, Wall wall) =>
        wall.Photo is null
        && (await LiveWallHolds.LoadPanelIdsAsync(db, wall.Id)).Count == 0
        && !await (await LiveWallHolds.QueryAsync(db, wall.Id)).AnyAsync();

    /// <summary>Refuses a wall without a photo of its own, unless it has nothing at all that would need one.</summary>
    private static async Task EnsureOldHoldsHaveAPhotoAsync(BlocwerkDbContext db, Wall wall)
    {
        if (wall.Photo is null && !await HasNothingLiveAsync(db, wall))
        {
            throw new UserFacingException(HoldsWithoutPhoto);
        }
    }
}
