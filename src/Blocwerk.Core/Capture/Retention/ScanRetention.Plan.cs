// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Retention;

/// <summary>What will be deleted when. Read only: the admin list and the job use the same answer.</summary>
public sealed partial class ScanRetention
{
    /// <summary>Every scan with a deletion date (of one wall or one scan when given), soonest first.</summary>
    public async Task<IReadOnlyList<ScanRetentionItem>> PlanAsync(CancellationToken ct, Guid? wallId = null, Guid? scanId = null)
    {
        if (!storage.HasFolder)
        {
            return [];
        }

        await using var db = dbContextFactory.CreateDbContext();
        var rows = await db.WallScans.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.Capture.GeometryMode == WallCaptureGeometryMode.Device
                        && (scanId == null || s.CaptureId == scanId) && (wallId == null || s.Capture.WallId == wallId)
                        && (s.Capture.Status == WallCaptureStatus.Received || s.Capture.Status == WallCaptureStatus.Imported
                            || s.Capture.Status == WallCaptureStatus.ProcessingFailed))
            .Select(s => new ScanRow(
                s.CaptureId, s.Capture.WallId, s.Capture.Wall.Name, s.Capture.Status, s.ReceivedAt, s.Capture.UpdatedAt, s.PointCloudPath != null))
            .ToListAsync(ct);

        var items = new List<ScanRetentionItem>();
        foreach (var row in rows.Where(r => ScanRawFiles.RemovedAt(storage, r.ScanId) is null))
        {
            var item = row.Status == WallCaptureStatus.Imported ? await AfterUpdateAsync(db, row, ct) : Unprocessed(row);
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return items.OrderBy(i => i.DeletesAt).ToList();
    }

    /// <summary>An imported scan: dated only once its update was applied or discarded.</summary>
    private async Task<ScanRetentionItem?> AfterUpdateAsync(BlocwerkDbContext db, ScanRow row, CancellationToken ct)
    {
        if (options.RawAfterUpdate is not { } keep
            || await WallScanProcessService.ScanRunAsync(db, files, row.ScanId, ct) is not
            { Status: WallRefreshStatus.Done or WallRefreshStatus.Discarded } run)
        {
            return null;
        }

        return Item(row, unprocessed: false, removesScan: false, (run.CompletedAt ?? run.UpdatedAt) + keep, null, null);
    }

    private ScanRetentionItem? Unprocessed(ScanRow row)
    {
        if (options.Unprocessed is not { } keep || row.ReceivedAt is not { } received)
        {
            return null;
        }

        // A failed run restarts the clock, and a warning from before it no longer counts.
        var since = row.UpdatedAt > received ? row.UpdatedAt.Value : received;
        var warned = ScanRawFiles.WarnedAt(storage, row.ScanId) is { } at && at >= since ? at : (DateTimeOffset?)null;
        var noticeEnds = (warned ?? time.GetUtcNow()) + options.WarningLead;
        var due = since + keep > noticeEnds ? since + keep : noticeEnds;
        return Item(row, unprocessed: true, removesScan: !row.HasPointCloud, due, since + keep - options.WarningLead, warned);
    }

    private ScanRetentionItem Item(
        ScanRow row, bool unprocessed, bool removesScan, DateTimeOffset due, DateTimeOffset? warnFrom, DateTimeOffset? warned) =>
        new(row.ScanId, row.WallId, row.WallName, row.ReceivedAt, unprocessed, removesScan, due, warnFrom, warned,
            ScanRawFiles.Size(storage, row.ScanId));
}
