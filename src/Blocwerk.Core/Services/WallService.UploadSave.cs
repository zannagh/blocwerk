// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldStacks;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    /// <summary>Why a first photo is not saved: the wall's 3D scan was faster.</summary>
    public const string ScanCameFirst = "This wall got its photos from a 3D scan meanwhile, so your photo was not used.";

    /// <summary>
    /// Saves an uploaded photo and its detected holds under the wall's hold-write lock. The centre panel's photo and
    /// PhotoRevision change here: a panel crop checks and writes that revision under the same lock, so the two take
    /// turns and a crop of the replaced photo cannot overwrite the new one. A promote also runs under it and can move
    /// the generation while detection ran outside, so the generation is read again here and the holds join it.
    /// A training photo made from the replaced picture is taken back in the same transaction.
    /// With <paramref name="searchDue"/> the same save marks the centre panel's holds as still to be searched for.
    /// </summary>
    private async Task SaveUploadedPhotoAsync(
        BlocwerkDbContext db, Wall wall, IReadOnlyCollection<Hold> newHolds, bool searchDue = false)
    {
        using (await WallHoldWriteLock.AcquireAsync(wall.Id))
        {
            var generation = await db.Walls.Where(w => w.Id == wall.Id).Select(w => w.CurrentGeneration).SingleAsync();
            var tracked = db.Entry(wall).Property(w => w.CurrentGeneration);
            if (tracked.CurrentValue == 0 && generation > 0 && db.Entry(wall).Property(w => w.Photo).OriginalValue is null)
            {
                // The wall was empty when this upload began, and its first scan went live while the holds were looked for.
                throw new UserFacingException(ScanCameFirst);
            }

            tracked.OriginalValue = generation;
            tracked.CurrentValue = generation;
            foreach (var hold in newHolds)
            {
                hold.Generation = generation;
            }

            await using var transaction = await db.Database.BeginTransactionAsync();
            var trainingPhotos = await EnsureCenterPanelAsync(db, wall);
            if (searchDue)
            {
                foreach (var panel in db.WallPanels.Local.Where(p => p.WallId == wall.Id && p.Col == 0 && p.Row == 0 && p.Photo != null))
                {
                    panel.PendingDetectionRevision = panel.PhotoRevision;
                }
            }

            await HoldStacker.StackNewAsync(db, newHolds);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            trainingFiles?.TryDelete(trainingPhotos);
        }
    }
}
