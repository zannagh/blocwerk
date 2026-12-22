// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// "Throw this scan away and start again": a wall whose only content is its first scan goes back to a wall without anything,
/// as long as nobody has set a boulder on it. The scan keeps its result, so it can be tried again, also with other photos.
/// </summary>
public sealed partial class WallScanProcessService
{
    /// <summary>Why a wall cannot start again.</summary>
    public const string StartAgainRefusal =
        "Starting again is only possible while the first scan is all the wall has and nobody has set a boulder on it.";

    /// <summary>Why starting again waits.</summary>
    public const string StartAgainBusyRefusal = "An update or a scan of this wall is still open. Finish or discard it first.";

    /// <summary>The scan's reason after the wall started again; the wall page's line knows such a scan by it.</summary>
    public const string StartedAgainReason = "The wall was started again.";

    /// <summary>The scan's stage after the wall started again.</summary>
    public const string StartedAgainStage = "The wall was started again. Retry uses this scan once more; or upload a new scan.";

    /// <summary>The label of the change-journal batch.</summary>
    public const string StartAgainBatchLabel = "first-scan-start-again";

    public async Task<ScanStartAgain?> GetStartAgainAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        return await FirstScanAsync(db, wallId, ct) is { } first && !await StartAgainBusyAsync(db, wallId, ct)
            ? await DescribeStartAgainAsync(db, wallId, first, ct)
            : null;
    }

    public async Task StartAgainAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        await CaptureImportLocks.RunAsync(scanId, async () =>
        {
            using var holdWrite = await WallHoldWriteLock.AcquireAsync(wallId, ct: ct);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await WallVersionLock.TakeAsync(db, wallId, ct);
            if (await StartAgainBusyAsync(db, wallId, ct))
            {
                throw new ScanUploadException(ScanUploadException.Conflict, StartAgainBusyRefusal);
            }

            if (await FirstScanAsync(db, wallId, ct) is not { } first || first.ScanId != scanId)
            {
                throw new ScanUploadException(ScanUploadException.Conflict, StartAgainRefusal);
            }

            await TakeBackAsync(db, wallId, first, ct);
            await transaction.CommitAsync(ct);
            logger.LogInformation("Wall {WallId} started again by {UserId}: scan {ScanId} taken back", wallId, db.CurrentUserId, scanId);
            return true;
        }, ct);
    }

    /// <summary>The scan whose confirmed model and first update are all the wall has, with its job and model; null otherwise.</summary>
    private static async Task<(Guid ScanId, Guid JobId, Guid ModelId)?> FirstScanAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var generation = await db.Walls.Where(w => w.Id == wallId).Select(w => (int?)w.CurrentGeneration).FirstOrDefaultAsync(ct);
        var model = await db.WallGeometryModels.AsNoTracking().Where(m => m.WallId == wallId && m.IsActive)
            .Select(m => new { m.Id, m.Source }).FirstOrDefaultAsync(ct);
        if (generation is not (0 or 1) || model is null
            || await db.Boulders.IgnoreQueryFilters().AnyAsync(b => b.WallId == wallId, ct)
            || await db.ActivityLog.IgnoreQueryFilters().AnyAsync(a => a.WallId == wallId && a.Type == ActivityType.WallPhotoUploaded, ct))
        {
            return null;
        }

        // Generation 1 must be the scan's own update, and nothing may be left from before it.
        if (await db.WallPanels.AnyAsync(p => p.WallId == wallId && p.Generation != 1, ct)
            || await db.Holds.IgnoreQueryFilters().AnyAsync(h => h.WallId == wallId && h.Generation != 1, ct)
            || (generation == 1 && !await db.WallUpdateSessions.AnyAsync(
                s => s.WallId == wallId && s.StagedGeneration == 1 && s.Status == WallUpdateSessionStatus.Promoted && s.ScanModelId == model.Id, ct)))
        {
            return null;
        }

        var jobs = await db.GpuJobs.AsNoTracking().Where(j => j.WallId == wallId && j.Kind == GpuJobKind.ProcessScan)
            .Select(j => new { j.Id, j.CaptureId }).ToListAsync(ct);
        return jobs.FirstOrDefault(j => ScanResultImporter.ProposalSource(j.Id) == model.Source) is { } job
            ? (job.CaptureId, job.Id, model.Id)
            : null;
    }

    private static async Task<bool> StartAgainBusyAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        await HasOpenUpdateAsync(db, wallId, ct)
        || await db.WallCaptures.AnyAsync(
            c => c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device
                && c.Status >= WallCaptureStatus.ProcessingQueued && c.Status <= WallCaptureStatus.Importing, ct);

    private async Task<ScanStartAgain> DescribeStartAgainAsync(
        BlocwerkDbContext db, Guid wallId, (Guid ScanId, Guid JobId, Guid ModelId) first, CancellationToken ct)
    {
        var angle = await db.Walls.Where(w => w.Id == wallId).Select(w => w.Angle).FirstAsync(ct);
        return new ScanStartAgain(
            first.ScanId,
            await db.WallPanels.CountAsync(p => p.WallId == wallId && p.Photo != null, ct),
            await db.Holds.CountAsync(h => h.WallId == wallId, ct),
            AngleBefore(first.ScanId, first.JobId, angle));
    }

    /// <summary>The angle typed before the model was confirmed, unless somebody changed the confirmed one since.</summary>
    private int? AngleBefore(Guid scanId, Guid jobId, int now) =>
        new ScanJobFiles(files).RecordedAngles(scanId, jobId) is { } angles && angles.Confirmed == now ? angles.Before : null;

    private async Task TakeBackAsync(BlocwerkDbContext db, Guid wallId, (Guid ScanId, Guid JobId, Guid ModelId) first, CancellationToken ct)
    {
        using var feedScope = FeedScope.Begin(wallId, StartAgainBatchLabel);
        using var batch = journal?.BeginBatch(StartAgainBatchLabel, ChangeJournalScopeKind.Wall, wallId);
        var holds = await db.Holds.Where(h => h.WallId == wallId).ToListAsync(ct);
        await HoldDeletion.PrepareHoldsForDeleteAsync(db, holds.Select(h => h.Id).ToList(), HoldDeleteBoulderPolicy.LeaveUntouched, ct: ct);
        db.Holds.RemoveRange(holds);
        db.WallPanels.RemoveRange(await db.WallPanels.Where(p => p.WallId == wallId).ToListAsync(ct));
        db.WallLookOverFindings.RemoveRange(await db.WallLookOverFindings.Where(f => f.WallId == wallId).ToListAsync(ct));

        // Kept as the wall's history, under a source no later proposal of the same job is taken for.
        var model = await db.WallGeometryModels.FirstAsync(m => m.Id == first.ModelId, ct);
        (model.IsActive, model.RetiredAt, model.Source) = (false, DateTimeOffset.UtcNow, $"{model.Source} (started again)");

        // A segment the model made is bound to it; any other was the wall's before and only loses what the model measured.
        var segments = await db.WallSegments.Where(s => s.WallId == wallId).ToListAsync(ct);
        db.WallSegments.RemoveRange(segments.Where(s => s.MarkerSegmentIndex != null));
        WallGeometrySummary.ClearMeasured(segments.Where(s => s.MarkerSegmentIndex == null).ToList());

        await EmptyWallAsync(db, wallId, first, ct);
        await ReturnScanAsync(db, first, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task EmptyWallAsync(BlocwerkDbContext db, Guid wallId, (Guid ScanId, Guid JobId, Guid ModelId) first, CancellationToken ct)
    {
        var wall = await db.Walls.FirstAsync(w => w.Id == wallId, ct);
        wall.Angle = AngleBefore(first.ScanId, first.JobId, wall.Angle) ?? wall.Angle;
        (wall.Photo, wall.PhotoContentType, wall.PhotoSha256) = (null, null, null);

        // Generation 0 again: the next scan is the wall's first once more.
        (wall.CurrentGeneration, wall.KeptHoldsGeneration, wall.LinksFinalizedGeneration, wall.LastResetAt) = (0, null, null, null);
        (wall.LookOverPendingSince, wall.LookOverGeneration, wall.LookOverCompletedAt, wall.LookOverCompletedByUserId) = (null, null, null, null);
    }

    /// <summary>The scan can be tried again: its kept result, or a new run when other photos are chosen.</summary>
    private static async Task ReturnScanAsync(BlocwerkDbContext db, (Guid ScanId, Guid JobId, Guid ModelId) first, CancellationToken ct)
    {
        // A job that still counts as installed would not be imported again.
        (await db.GpuJobs.FirstAsync(j => j.Id == first.JobId, ct)).InstalledAt = null;
        var capture = await db.WallCaptures.FirstAsync(c => c.Id == first.ScanId, ct);
        (capture.Status, capture.Stage, capture.Error) = (WallCaptureStatus.ProcessingFailed, StartedAgainStage, StartedAgainReason);
    }
}
