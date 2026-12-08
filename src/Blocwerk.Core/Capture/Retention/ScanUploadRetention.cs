// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Retention;

/// <summary>
/// An iPhone scan upload (<see cref="ScanStorage"/>) that was begun but never committed, and in which nothing changed for
/// <see cref="WallCapturePipelineOptions.ImportStagingLifetime"/>, is removed with its draft capture: begin it again to
/// continue. A scan folder whose capture is gone (its wall was deleted) goes too. A RECEIVED scan is never touched here
/// (<see cref="ScanRetention"/> has its rules), nor anything processing later keeps in its folder (its point cloud). Unlike the other
/// retention rules this one also deletes while <see cref="WallCapturePipelineOptions.RetentionDryRun"/> is set: an
/// unfinished upload is the server's own staging, not anybody's data, and left alone it would fill the disk.
/// </summary>
public static class ScanUploadRetention
{
    /// <summary>Deletes the abandoned scan uploads, dry run or not, and says how many and how many bytes that freed.</summary>
    public static async Task<RetentionOutcome> RunAsync(
        RootDbContextFactory dbContextFactory, ICaptureFileStore files, WallCapturePipelineOptions options, DateTimeOffset now,
        ILogger logger, CancellationToken ct)
    {
        var storage = new ScanStorage(files);
        if (!storage.HasFolder)
        {
            return RetentionOutcome.None;
        }

        var cutoff = now - options.ImportStagingLifetime;
        var outcome = RetentionOutcome.None;
        foreach (var scanId in storage.List())
        {
            if (WallScanService.IsBusy(scanId))
            {
                continue;
            }

            if (await IsKeptAsync(dbContextFactory, scanId, ct))
            {
                await RemoveStalePartsAsync(storage, scanId, cutoff, logger, ct);
                continue;
            }

            if (!(storage.LastActivity(scanId) < cutoff))
            {
                continue;
            }

            outcome += await CaptureImportLocks.RunAsync(scanId, () => RemoveAsync(dbContextFactory, storage, scanId, cutoff, logger, ct), ct);
        }

        return outcome;
    }

    /// <summary>A crashed point cloud copy's leftovers in a kept scan (<c>derived/*.part</c>), under the scan's lock.</summary>
    private static Task<int> RemoveStalePartsAsync(ScanStorage storage, Guid scanId, DateTimeOffset cutoff, ILogger logger, CancellationToken ct) =>
        CaptureImportLocks.RunAsync(scanId, () =>
        {
            var folder = Path.GetDirectoryName(storage.FilePath(scanId, ScanStorage.PointCloudFile))!;
            var removed = ScanImport.ScanPointCloudFiles.RemoveParts(folder, cutoff);
            if (removed > 0)
            {
                logger.LogInformation("Removed {Count} unfinished point cloud copies of scan {ScanId}", removed, scanId);
            }

            return Task.FromResult(removed);
        }, ct);

    /// <summary>
    /// True for a scan past its upload (its capture exists and is no draft), and for any scan that holds its cleaned point
    /// cloud: that is kept for good.
    /// </summary>
    private static async Task<bool> IsKeptAsync(RootDbContextFactory dbContextFactory, Guid scanId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return await db.WallCaptures.AnyAsync(c => c.Id == scanId && c.Status != WallCaptureStatus.Draft, ct)
            || await db.WallScans.AnyAsync(s => s.CaptureId == scanId && s.PointCloudPath != null, ct);
    }

    private static async Task<RetentionOutcome> RemoveAsync(
        RootDbContextFactory dbContextFactory, ScanStorage storage, Guid scanId, DateTimeOffset cutoff, ILogger logger, CancellationToken ct)
    {
        // Checked again under the lock: a request that held it may have touched or committed the scan.
        if (WallScanService.FilesBusy(scanId) || !(storage.LastActivity(scanId) < cutoff) || await IsKeptAsync(dbContextFactory, scanId, ct))
        {
            return RetentionOutcome.None;
        }

        var size = RetentionFiles.FolderSize(storage.Folder(scanId));
        try
        {
            await using (var db = dbContextFactory.CreateDbContext())
            {
                if (await db.WallCaptures.FirstOrDefaultAsync(c => c.Id == scanId && c.Status == WallCaptureStatus.Draft, ct) is { } draft)
                {
                    db.WallCaptures.Remove(draft);
                    await db.SaveChangesAsync(ct);
                }
            }

            storage.Delete(scanId);
            ScanFileTables.Forget(scanId);
            logger.LogInformation(
                "Removed the abandoned scan upload {ScanId}, freeing {Size} ({Bytes} bytes)", scanId, RetentionFiles.Format(size), size);
            return new(1, size);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not remove the abandoned scan upload {ScanId}; the next sweep retries", scanId);
            return RetentionOutcome.None;
        }
    }
}
