// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>The wall's recent scans, for its settings page.</summary>
public sealed partial class WallScanService
{
    public async Task<IReadOnlyList<WallScanSummary>> ListAsync(Guid wallId, CancellationToken ct)
    {
        var db = await OpenForUploaderAsync(wallId, ct);
        await using (db)
        {
            var rows = await db.WallScans.AsNoTracking()
                .Where(s => s.Capture.WallId == wallId && s.Capture.GeometryMode == WallCaptureGeometryMode.Device)
                .Select(s => new { s.CaptureId, s.Capture.CreatedAt, s.ReceivedAt, s.Capture.Stage, s.Capture.Status, s.DeviceModel, s.TotalBytes, s.Synthetic, s.PlacementJson })
                .ToListAsync(ct);

            // A dry run deletes nothing, so the wall's admins are given no date.
            var planned = retention is null || retention.Options.DryRun
                ? new Dictionary<Guid, Retention.ScanRetentionItem>()
                : (await retention.PlanAsync(ct, wallId)).Where(i => !i.Resumes).ToDictionary(i => i.ScanId);

            // Ordered in memory: SQLite (the tests) cannot order by DateTimeOffset.
            return rows.OrderByDescending(r => r.CreatedAt)
                .Take(10)
                .Select(r => new WallScanSummary(
                    r.CaptureId, r.CreatedAt, r.ReceivedAt, r.Stage, r.DeviceModel, r.TotalBytes, r.Synthetic, r.Status,
                    planned.GetValueOrDefault(r.CaptureId)?.DeletesAt,
                    planned.GetValueOrDefault(r.CaptureId)?.RemovesScan ?? false,
                    storage.HasFolder ? ScanRawFiles.RemovedAt(storage, r.CaptureId) : null,
                    storage.HasFolder && ScanRawFiles.RemovingSince(storage, r.CaptureId) is not null,
                    Processing.ScanPlacementReport.FromStored(r.PlacementJson)))
                .ToList();
        }
    }
}
