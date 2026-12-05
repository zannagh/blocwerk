// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Processing an imported scan again: only when the update its import opened was DISCARDED. An applied update is refused,
/// because importing the same scan again would stack a second generation from it; an update still open is finished or
/// discarded first. The kept result is imported again (no new run), acting as the admin who presses it.
/// </summary>
public sealed partial class WallScanProcessService
{
    public const string AppliedRefusal =
        "This scan's update was applied. Processing the same scan again would apply it a second time; upload a new scan instead.";

    public const string OpenRefusal = "This scan's update is still open. Apply or discard it first.";

    public const string UnknownRunRefusal = "This scan's update cannot be found, so the scan cannot be processed again.";

    /// <summary>Why an imported scan may not be processed again, or null when its update was discarded.</summary>
    private async Task<string?> ImportedBlockAsync(BlocwerkDbContext db, WallCapture capture, CancellationToken ct) =>
        (await ScanRunAsync(db, capture.Id, ct))?.Status switch
        {
            WallRefreshStatus.Discarded => null,
            WallRefreshStatus.Done => AppliedRefusal,
            null => UnknownRunRefusal,
            <= WallRefreshStatus.Applying => OpenRefusal,
            _ => UnknownRunRefusal,
        };

    /// <summary>
    /// The update run the scan's latest import opened: the one recorded with the job, else (imports from before that record)
    /// the wall's first run opened after the job's result arrived.
    /// </summary>
    private async Task<WallRefresh?> ScanRunAsync(BlocwerkDbContext db, Guid scanId, CancellationToken ct)
    {
        if (await LatestJobAsync(db, scanId, ct) is not { } job)
        {
            return null;
        }

        if (new ScanJobFiles(files).RecordedRun(scanId, job.Id) is { } recorded)
        {
            return await db.WallRefreshes.AsNoTracking().FirstOrDefaultAsync(r => r.Id == recorded, ct);
        }

        var since = job.CompletedAt ?? job.CreatedAt;
        var runs = await db.WallRefreshes.AsNoTracking().Where(r => r.WallId == job.WallId).ToListAsync(ct);

        // Filtered in memory: SQLite (the tests) cannot compare DateTimeOffset.
        return runs.Where(r => r.CreatedAt >= since).OrderBy(r => r.CreatedAt).FirstOrDefault();
    }

    /// <summary>The kept result is imported anew: its job counts as not installed, the scan as waiting for the import.</summary>
    private async Task ReopenKeptAsync(BlocwerkDbContext db, WallCapture capture, Guid jobId, CancellationToken ct)
    {
        var job = await db.GpuJobs.FirstAsync(j => j.Id == jobId, ct);
        job.InstalledAt = null;
        capture.Status = WallCaptureStatus.ProcessingQueued;
        capture.Stage = ReimportStage;
        capture.Error = null;
        await db.SaveChangesAsync(ct);
    }
}
