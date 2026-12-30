// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining.Walls;

public sealed class TrainingPanelNotice(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext? kioskContext = null) : ITrainingPanelNotice
{
    public async Task<bool> HasTrainingPhotoAsync(Guid wallId, Guid panelId, CancellationToken ct = default)
    {
        try
        {
            KioskGuard.EnsureNotKiosk(kioskContext, "Cropping a panel photo");
            var user = await currentUserService.GetCurrentUserAsync();
            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, ct);

            // The rule of TrainingWallConsents.TakeBackPanelsAsync: the picture counts, also under an earlier panel.
            var same = db.WallPanels.IgnoreQueryFilters()
                .Where(p => p.WallId == wallId && db.WallPanels.IgnoreQueryFilters()
                    .Any(q => q.Id == panelId && q.PhotoSha256 != null && q.PhotoSha256 == p.PhotoSha256))
                .Select(p => p.Id);
            return await db.TrainingProjects.AnyAsync(
                p => p.SourceWallId == wallId && p.SourcePanelId != null
                    && (p.SourcePanelId == panelId || same.Contains(p.SourcePanelId.Value)),
                ct);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or KioskRestrictedException
            or ApiKeySessionRestrictedException or UserFacingException)
        {
            return false;
        }
    }
}
