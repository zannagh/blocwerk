// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public Task<Wall> UploadPhotoAsync(Guid wallId, byte[] photo, string contentType, bool autoDetect = true) =>
        StorePhotoAsync(wallId, photo, contentType, autoDetect, searchDue: false);

    private async Task<Wall> StorePhotoAsync(Guid wallId, byte[] photo, string contentType, bool detectNow, bool searchDue)
    {
        // The upload is stored at full resolution with its pixels untouched: hold detection below, and
        // every later alignment or re-detection pass, must see the camera's original. Only location and
        // other metadata are removed (the EXIF orientation stays). Browsers are served downscaled
        // variants derived from this original instead (see IImageVariantCache).
        using var op = BlocwerkMetrics.TimeOperation("Wall.UploadPhoto", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);
            photo = StoredPhotoSanitizer.Sanitize(photo);

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for photo upload by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            wall.Photo = photo;
            wall.PhotoContentType = contentType;

            if (!detectNow)
            {
                await SaveUploadedPhotoAsync(db, wall, [], searchDue);
                await _activityLogService.LogAsync(wallId, null, ActivityType.WallPhotoUploaded);
                _logger.LogInformation("Photo uploaded to wall {WallId} by {UserId}, hold search due: {SearchDue}", wallId, user.Id, searchDue);
                return wall;
            }

            var (newHolds, kept) = await DetectPhotoAsync(db, wall, photo, CancellationToken.None);
            // Detection ran outside the lock; the save takes it.
            await SaveUploadedPhotoAsync(db, wall, newHolds);
            await _activityLogService.LogAsync(wallId, null, ActivityType.WallPhotoUploaded, $"{kept} holds detected");
            _logger.LogInformation("Photo uploaded to wall {WallId} by {UserId} with {DetectedHoldCount} holds detected", wallId, user.Id, kept);
            return wall;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Every wall is a big wall: keeps the (0,0) center panel in step with a freshly-uploaded photo and
    /// flags the wall multi-image, re-parenting the wall's current-generation unassigned holds (both the
    /// just-detected, still-tracked ones and any already persisted) onto it. When no live center panel
    /// exists yet it seeds one (shared with the startup converge, <see cref="WallCenterPanelConvergence"/>);
    /// when one already exists it REFRESHES that panel's bytes so a re-upload serves the new image and
    /// parents the new holds instead of orphaning them. Replaces the removed <c>EnableMultiImageAsync</c>
    /// toggle for the upload path. The caller has a transaction open and commits.
    /// </summary>
    /// <returns>The files of the training photo made from a replaced picture, to remove after the commit.</returns>
    private static async Task<List<string?>> EnsureCenterPanelAsync(BlocwerkDbContext db, Wall wall)
    {
        var panels = await db.WallPanels.Where(p => p.WallId == wall.Id).ToListAsync();

        var unassigned = await UnassignedHoldsAsync(db, wall);
        var liveCenter = panels
            .Where(p => p.Col == 0 && p.Row == 0 && p.Photo != null)
            .OrderByDescending(p => p.Generation)
            .ThenBy(p => p.Id)
            .FirstOrDefault();
        if (liveCenter is not null)
        {
            return await ReplaceCenterPhotoAsync(db, wall, liveCenter, unassigned);
        }

        WallCenterPanelConvergence.EnsureCenterPanel(db, wall, panels, unassigned);
        return [];
    }

    /// <summary>The current holds that stand on no panel yet: those just detected, not saved so far, and any saved before.</summary>
    private static async Task<List<Hold>> UnassignedHoldsAsync(BlocwerkDbContext db, Wall wall)
    {
        var unassigned = db.Holds.Local
            .Where(h => h.WallId == wall.Id
                && h.Generation == wall.CurrentGeneration
                && h.WallPanelId == null)
            .ToList();
        var persisted = await db.Holds
            .Where(h => h.WallId == wall.Id
                && h.Generation == wall.CurrentGeneration
                && h.WallPanelId == null)
            .ToListAsync();
        foreach (var hold in persisted)
        {
            if (!unassigned.Contains(hold))
            {
                unassigned.Add(hold);
            }
        }

        return unassigned;
    }

    /// <summary>Puts the wall's new photo on its live center panel, with the freshly detected holds. The caller commits.</summary>
    /// <returns>The files of the training photo made from the replaced picture, to remove after the commit.</returns>
    private static async Task<List<string?>> ReplaceCenterPhotoAsync(BlocwerkDbContext db, Wall wall, WallPanel liveCenter, List<Hold> unassigned)
    {
        // Re-upload onto an existing big wall: refresh the live center panel's bytes and adopt the
        // freshly-detected (still null-panel) holds so /photo and the panel hold reads stay in step.
        // Full re-capture/generation semantics are a later phase; here we only keep it consistent.
        //
        // The prior detection set already parented to this panel would otherwise survive alongside the
        // fresh set and double up. Drop the panel's current-generation auto-detected holds that no
        // boulder references before adopting the new ones — boulder-safe: manual holds and any hold a
        // BoulderHold points at stay put (mirrors the re-detect contract of PanelRedetectService). On a
        // first upload no live center panel exists yet, so this path never runs and nothing is removed.
        await RemoveReplacedCenterPanelAutoHoldsAsync(db, wall, liveCenter.Id);
        var trainingPhotos = await TrainingWallConsents.TakeBackPanelsAsync(
            db, wall.Id, [liveCenter.Id], DateTimeOffset.UtcNow, CancellationToken.None);

        liveCenter.Photo = wall.Photo is null ? null : (byte[])wall.Photo.Clone();
        liveCenter.PhotoContentType = wall.PhotoContentType;
        liveCenter.PhotoRevision++;

        // A crop of the replaced photo no longer applies: its kept original would bring the old photo back.
        var crop = await db.WallPanelCrops.FirstOrDefaultAsync(c => c.WallPanelId == liveCenter.Id);
        if (crop is not null)
        {
            db.WallPanelCrops.Remove(crop);
        }

        foreach (var hold in unassigned)
        {
            hold.WallPanelId = liveCenter.Id;
        }

        return trainingPhotos;
    }

    /// <summary>
    /// Removes the center panel's current-generation auto-detected holds that no boulder references, so a
    /// re-upload's fresh detection set replaces the previous one instead of layering on top of it. Manual
    /// holds and any hold a <see cref="BoulderHold"/> points at are always kept, so no boulder is orphaned
    /// (same boulder-safe contract as the panel re-detect). The caller commits.
    /// </summary>
    private static async Task RemoveReplacedCenterPanelAutoHoldsAsync(BlocwerkDbContext db, Wall wall, Guid centerPanelId)
    {
        var autoHolds = await db.Holds
            .Where(h => h.WallPanelId == centerPanelId
                && h.WallId == wall.Id
                && h.IsAutoDetected
                && h.Generation == wall.CurrentGeneration)
            .ToListAsync();
        if (autoHolds.Count == 0)
        {
            return;
        }

        var autoIds = autoHolds.Select(h => h.Id).ToList();
        var referenced = (await db.BoulderHolds
                .Where(bh => autoIds.Contains(bh.HoldId))
                .Select(bh => bh.HoldId)
                .Distinct()
                .ToListAsync())
            .ToHashSet();

        var removable = autoHolds.Where(h => !referenced.Contains(h.Id)).ToList();
        if (removable.Count > 0)
        {
            // Boulder-free by construction (referenced ones were just filtered out), so memberships
            // are left alone; lineage and panel links still have to be cleared.
            await HoldDeletion.PrepareHoldsForDeleteAsync(
                db, removable.Select(h => h.Id).ToList(), HoldDeleteBoulderPolicy.LeaveUntouched);
            db.Holds.RemoveRange(removable);
        }
    }
}
