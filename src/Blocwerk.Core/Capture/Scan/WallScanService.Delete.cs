// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// Delete: a site admin removes a received, imported or failed scan, its row, its jobs and its folder, to make room under the
/// limits. A scan being processed is refused until that is over.
/// </summary>
public sealed partial class WallScanService
{
    public async Task<bool> MayDeleteAsync(CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return !KioskViewing.IsVisitor(kioskContext) && kioskContext?.IsKiosk != true && await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct);
    }

    public async Task<bool> DeleteAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        KioskGuard.EnsureNotKiosk(kioskContext, db, "Removing an iPhone scan");
        if (KioskViewing.IsVisitor(kioskContext))
        {
            throw new UnauthorizedAccessException($"A visitor may not remove scans of wall {wallId}.");
        }

        await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
        return await CaptureImportLocks.RunAsync(scanId, () => DeleteLockedAsync(db, wallId, scanId, ct), ct);
    }

    private async Task<bool> DeleteLockedAsync(BlocwerkDbContext db, Guid wallId, Guid scanId, CancellationToken ct)
    {
        var capture = await db.WallCaptures.IgnoreQueryFilters().FirstOrDefaultAsync(
                          c => c.Id == scanId && c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device, ct)
                      ?? throw new ScanUploadException(ScanUploadException.NotFound, "There is no scan with this id on this wall.");
        if (ScanStates.IsBusy(capture.Status))
        {
            throw new ScanUploadException(ScanUploadException.Conflict, "This scan is being processed; wait until that is over.");
        }

        if (!ScanStates.MayDelete(capture.Status))
        {
            throw new ScanUploadException(
                ScanUploadException.Conflict, "Only a received scan can be removed here; an unfinished upload is removed by retention.");
        }

        await RemoveScanAsync(db, files, capture, logger, ct);
        logger.LogInformation("Scan {ScanId} on wall {WallId}: removed by user {UserId}", scanId, wallId, db.CurrentUserId);
        return true;
    }

    /// <summary>Removes a scan: its row, its jobs and every file. The caller holds the scan's lock.</summary>
    internal static async Task RemoveScanAsync(
        BlocwerkDbContext db, ICaptureFileStore files, WallCapture capture, ILogger logger, CancellationToken ct)
    {
        // The scan's jobs go with it (cascade); their bundles and results are in the capture store, not the scan's folder.
        var scanId = capture.Id;
        var jobFiles = (await db.GpuJobs.IgnoreQueryFilters().AsNoTracking().Where(j => j.CaptureId == scanId).ToListAsync(ct))
            .SelectMany(Runners.GpuJobQueue.FilesOf).ToList();
        db.WallCaptures.Remove(capture);
        await db.SaveChangesAsync(ct);
        ScanFileTables.Forget(scanId);
        DeleteJobFiles(files, jobFiles, scanId, logger);
        var storage = new ScanStorage(files);
        if (storage.HasFolder)
        {
            // Left to the scan upload retention (a folder whose capture is gone) when it cannot go now.
            try
            {
                storage.Delete(scanId);
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Could not remove the folder of scan {ScanId}; the scan retention removes it", scanId);
            }
        }
    }

    /// <summary>Deletes the removed scan's job files; one that cannot go is left to the capture sweep (an orphan).</summary>
    private static void DeleteJobFiles(ICaptureFileStore files, IEnumerable<string> paths, Guid scanId, ILogger logger)
    {
        foreach (var path in paths)
        {
            try
            {
                files.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not delete {File} of removed scan {ScanId}; the capture sweep removes it", path, scanId);
            }
        }
    }
}
