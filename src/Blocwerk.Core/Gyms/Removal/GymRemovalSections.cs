// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Removal;

/// <summary>
/// The sections of a deleted gym, after its boulders: photos, holds and the rest go; a section that still has a logged
/// boulder stays as a name, closed and nobody's, and any other goes altogether.
/// </summary>
internal static class GymRemovalSections
{
    public static async Task StripAsync(BlocwerkDbContext db, IReadOnlyList<Guid> ids, bool removeNames, CancellationToken ct)
    {
        await db.ActivityLog.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        await db.ContentReports.IgnoreQueryFilters().Where(x => x.WallId != null && ids.Contains(x.WallId.Value)).ExecuteDeleteAsync(ct);
        await db.SectionResetPlans.IgnoreQueryFilters().Where(x => ids.Contains(x.SectionId)).ExecuteDeleteAsync(ct);
        await db.HoldLinks.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        await db.HoldGenerationLinks.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        await db.Holds.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        // A section that stays as a name keeps no products of its own, and none waits for an admin.
        await db.WallHoldProducts.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        await db.HoldProductModels.IgnoreQueryFilters().Where(x => x.WallId != null && ids.Contains(x.WallId.Value)).ExecuteDeleteAsync(ct);
        await db.WallPanels.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        await db.WallImages.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        await db.WallChanges.IgnoreQueryFilters().Where(x => x.WallId != null && ids.Contains(x.WallId.Value)).ExecuteDeleteAsync(ct);
        await db.WallMembers.IgnoreQueryFilters().Where(x => ids.Contains(x.WallId)).ExecuteDeleteAsync(ct);
        await DeleteEmptyAsync(db, ids, ct);

        var rest = db.Walls.IgnoreQueryFilters().Where(w => ids.Contains(w.Id));
        await rest.ExecuteUpdateAsync(
            s => s.SetProperty(w => w.OwnerId, GhostUser.Id).SetProperty(w => w.IsActive, false).SetProperty(w => w.UnderMaintenance, true)
                .SetProperty(w => w.Description, (string?)null).SetProperty(w => w.Photo, (byte[]?)null)
                .SetProperty(w => w.StagedPhoto, (byte[]?)null).SetProperty(w => w.ShareToken, (string?)null)
                .SetProperty(w => w.JoinToken, (string?)null),
            ct);
        if (removeNames)
        {
            await rest.ExecuteUpdateAsync(s => s.SetProperty(w => w.Name, GymRemovalNames.Section), ct);
        }
    }

    public static Task DeleteEmptyAsync(BlocwerkDbContext db, IReadOnlyList<Guid> ids, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters()
            .Where(w => ids.Contains(w.Id) && !db.Boulders.IgnoreQueryFilters().Any(b => b.WallId == w.Id))
            .ExecuteDeleteAsync(ct);
}
