// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Processing an imported scan again: only when the update its import opened was DISCARDED or failed: nothing of
/// the scan is on the wall then. An applied update is refused,
/// because importing the same scan again would stack a second generation from it; an update still open is finished or
/// discarded first. The kept result is imported again (no new run), acting as the admin who presses it.
/// </summary>
public sealed partial class WallScanProcessService
{
    public const string AppliedRefusal =
        "This scan's update was applied. Processing the same scan again would apply it a second time; upload a new scan instead.";

    public const string OpenRefusal = "This scan's update is still open. Apply or discard it first.";

    public const string RawGoneRefusal = "The raw files of this scan were deleted after the retention time; upload a new scan.";

    public const string UnknownRunRefusal = "This scan's update cannot be found, so the scan cannot be processed again.";

    /// <summary>Whether a start of the scan would be refused because its raw files are gone and no kept result takes their place.</summary>
    internal static async Task<bool> RefusedForRawFilesAsync(
        BlocwerkDbContext db, ICaptureFileStore files, Guid wallId, Guid scanId, WallCaptureStatus status, CancellationToken ct)
    {
        if (!RawGone(files, scanId))
        {
            return false;
        }

        var model = await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive, ct);
        return await ReusableJobAsync(db, files, scanId, status, model, ct) is null;
    }

    /// <summary>
    /// Why an imported scan may not be processed again, or null when its update came to nothing: discarded or failed. The
    /// update session is asked first: a step-by-step apply tells the run nothing, which then ends as discarded or failed.
    /// </summary>
    private async Task<string?> ImportedBlockAsync(BlocwerkDbContext db, WallCapture capture, CancellationToken ct)
    {
        if (await ScanRunAsync(db, files, capture.Id, ct) is not { } run)
        {
            return UnknownRunRefusal;
        }

        var session = await SessionStatusAsync(db, run, ct);
        return run.Status switch
        {
            _ when session == WallUpdateSessionStatus.Promoted => AppliedRefusal,
            WallRefreshStatus.Discarded or WallRefreshStatus.Failed => null,
            WallRefreshStatus.Done => session == WallUpdateSessionStatus.Discarded ? null : AppliedRefusal,
            _ => OpenRefusal,
        };
    }

    /// <summary>What became of the run's update session: only this says for sure whether the update is live.</summary>
    internal static Task<WallUpdateSessionStatus?> SessionStatusAsync(BlocwerkDbContext db, WallRefresh run, CancellationToken ct) =>
        db.WallUpdateSessions.Where(s => s.Id == run.UpdateSessionId).Select(s => (WallUpdateSessionStatus?)s.Status).FirstOrDefaultAsync(ct);

    /// <summary>
    /// The update run the scan's latest import opened: the one recorded with the job, else (imports from before that record)
    /// the wall's latest run without a 3D capture (a scan's run has none) opened up to when the job was marked installed:
    /// the import opens its run just before it stamps that (<c>ScanResultImporter</c>). Not the first run after the result
    /// arrived: a photo update opened and discarded in between would be taken for the scan's.
    /// </summary>
    internal static async Task<WallRefresh?> ScanRunAsync(BlocwerkDbContext db, ICaptureFileStore files, Guid scanId, CancellationToken ct)
    {
        if (await LatestJobAsync(db, scanId, ct) is not { } job)
        {
            return null;
        }

        if (new ScanJobFiles(files).RecordedRun(scanId, job.Id) is { } recorded)
        {
            return await db.WallRefreshes.AsNoTracking().FirstOrDefaultAsync(r => r.Id == recorded, ct);
        }

        if (job.InstalledAt is not { } installed)
        {
            return null;
        }

        var runs = await db.WallRefreshes.AsNoTracking().Where(r => r.WallId == job.WallId && r.CaptureId == null).ToListAsync(ct);

        // Filtered in memory: SQLite (the tests) cannot compare DateTimeOffset.
        return runs.Where(r => r.CreatedAt <= installed).OrderByDescending(r => r.CreatedAt).FirstOrDefault();
    }

    private static bool RawGone(ICaptureFileStore files, Guid scanId)
    {
        var storage = new ScanStorage(files);
        return storage.HasFolder && ScanRawFiles.IsGone(storage, scanId);
    }

    /// <summary>The kept result is imported anew: its job counts as not installed, the scan as waiting for the import.</summary>
    private async Task ReopenKeptAsync(BlocwerkDbContext db, WallCapture capture, Guid jobId, Guid? modelId, CancellationToken ct)
    {
        await using var transaction = await WallStartLock.HoldAsync(db, capture.WallId, ct);
        if (!await WallStartLock.StillActiveAsync(db, capture.WallId, modelId, ct))
        {
            throw new ScanUploadException(ScanUploadException.Conflict, ModelMovedRefusal);
        }

        var job = await db.GpuJobs.FirstAsync(j => j.Id == jobId, ct);
        job.InstalledAt = null;
        capture.Status = WallCaptureStatus.ProcessingQueued;
        capture.Stage = ReimportStage;
        capture.Error = null;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
