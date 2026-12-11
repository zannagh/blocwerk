// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldStacks;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    /// <summary>
    /// Saves an uploaded photo and its detected holds under the wall's hold-write lock. The centre panel's photo and
    /// PhotoRevision change here: a panel crop checks and writes that revision under the same lock, so the two take
    /// turns and a crop of the replaced photo cannot overwrite the new one. A promote also runs under it and can move
    /// the generation while detection ran outside, so the generation is read again here and the holds join it.
    /// </summary>
    private static async Task SaveUploadedPhotoAsync(BlocwerkDbContext db, Wall wall, IReadOnlyCollection<Hold> newHolds)
    {
        using (await WallHoldWriteLock.AcquireAsync(wall.Id))
        {
            var generation = await db.Walls.Where(w => w.Id == wall.Id).Select(w => w.CurrentGeneration).SingleAsync();
            var tracked = db.Entry(wall).Property(w => w.CurrentGeneration);
            tracked.OriginalValue = generation;
            tracked.CurrentValue = generation;
            foreach (var hold in newHolds)
            {
                hold.Generation = generation;
            }

            await EnsureCenterPanelAsync(db, wall);
            await HoldStacker.StackNewAsync(db, newHolds);
            await db.SaveChangesAsync();
        }
    }
}
