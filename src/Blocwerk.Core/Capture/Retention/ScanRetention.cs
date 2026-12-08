// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Retention;

/// <summary>
/// Retention of received iPhone scans (<see cref="ScanRetentionOptions"/>), run by <see cref="WallCaptureSweeper"/>:
/// <list type="bullet">
/// <item>the raw files of a scan whose update was applied or discarded go after <see cref="ScanRetentionOptions.RawAfterUpdate"/>;</item>
/// <item>a scan nobody processed (received, or failed) goes after <see cref="ScanRetentionOptions.Unprocessed"/>, never
/// sooner than <see cref="ScanRetentionOptions.WarningLead"/> after its admins were warned. One that has a point cloud
/// loses its raw files only.</item>
/// </list>
/// A scan being processed, or whose update is still open or cannot be found, is left alone.
/// </summary>
public sealed partial class ScanRetention(
    RootDbContextFactory dbContextFactory,
    ICaptureFileStore files,
    ScanRetentionOptions options,
    ILogger<ScanRetention> logger,
    IPushNotificationService? notifications = null,
    TimeProvider? clock = null)
{
    private readonly ScanStorage storage = new(files);

    private readonly TimeProvider time = clock ?? TimeProvider.System;

    public ScanRetentionOptions Options => options;

    /// <summary>Tests replace these two to see an unreadable folder or an interrupted delete.</summary>
    internal Func<ScanStorage, Guid, long> RawSize { get; set; } = ScanRawFiles.Size;

    internal Action<string> DeleteEntry { get; set; } = ScanRawFiles.DeleteEntry;

    /// <summary>Warns and deletes what is due; in a dry run only logs it. Answers what went (or would go).</summary>
    public async Task<RetentionOutcome> RunAsync(CancellationToken ct)
    {
        var outcome = RetentionOutcome.None;
        foreach (var item in await PlanAsync(ct))
        {
            if (options.DryRun)
            {
                outcome += Report(item);
                continue;
            }

            try
            {
                outcome += await CaptureImportLocks.RunAsync(item.ScanId, () => ApplyAsync(item.ScanId, ct), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Scan retention failed for scan {ScanId}; the next sweep retries", item.ScanId);
            }
        }

        return outcome;
    }

    private RetentionOutcome Report(ScanRetentionItem item)
    {
        if (item.DeletesAt > time.GetUtcNow() + (item.Unprocessed ? options.WarningLead : TimeSpan.Zero))
        {
            return RetentionOutcome.None;
        }

        logger.LogInformation(
            "Scan retention (dry run) would remove {What} of scan {ScanId} on wall {WallId} ({Size})",
            item.RemovesScan ? "all" : "the raw files", item.ScanId, item.WallId, RetentionFiles.Format(item.RawBytes));
        return new(1, item.RawBytes);
    }

    /// <summary>Under the scan's lock, from a fresh plan: it may have been processed since the list was made.</summary>
    private async Task<RetentionOutcome> ApplyAsync(Guid scanId, CancellationToken ct)
    {
        if (WallScanService.FilesBusy(scanId) || (await PlanAsync(ct, scanId: scanId)).FirstOrDefault() is not { } item)
        {
            return RetentionOutcome.None;
        }

        var now = time.GetUtcNow();
        if (item.Unprocessed && item.WarnedAt is null)
        {
            if (item.WarnFrom <= now)
            {
                await WarnAsync(item, now);
            }

            return RetentionOutcome.None;
        }

        if (item.DeletesAt > now)
        {
            return RetentionOutcome.None;
        }

        if (item.RemovesScan)
        {
            await using var db = dbContextFactory.CreateDbContext();
            var capture = await db.WallCaptures.IgnoreQueryFilters().FirstAsync(c => c.Id == scanId, ct);
            await WallScanService.RemoveScanAsync(db, files, capture, logger, ct);
        }
        else
        {
            ScanRawFiles.Delete(storage, scanId, now, DeleteEntry);
        }

        logger.LogInformation(
            "Scan retention removed {What} of scan {ScanId} on wall {WallId}, freeing {Size}",
            item.RemovesScan ? "all" : "the raw files", scanId, item.WallId, RetentionFiles.Format(item.RawBytes));
        return new(1, item.RawBytes);
    }

    /// <summary>
    /// Sent first, marked after: a send that throws is tried again by the next sweep and starts no countdown. The real push
    /// service swallows its own errors, so a push lost there still counts; the date in the wall's scan list is the other half
    /// of the warning.
    /// </summary>
    private async Task WarnAsync(ScanRetentionItem item, DateTimeOffset now)
    {
        if (notifications is not null)
        {
            await notifications.NotifyScanExpiringAsync(item.WallId, item.DeletesAt - now);
        }

        ScanRawFiles.MarkWarned(storage, item.ScanId, now);
        logger.LogWarning(
            "Scan {ScanId} on wall {WallId} was not processed and is deleted on {DeletesAt:u}", item.ScanId, item.WallId, item.DeletesAt);
    }
}
