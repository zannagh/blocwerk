// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining.Walls;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// "Empty this wall and start again": a wall whose only content is its first scan goes back to a wall without anything,
/// as long as nobody has set a boulder on it. The scan keeps its result, so it can be tried again, also with other photos.
/// </summary>
public sealed partial class WallScanProcessService
{
    /// <summary>Why a wall that no first scan made, or that was updated since, cannot start again; <see cref="StartAgainStops"/> has the rest.</summary>
    public const string StartAgainRefusal =
        "Starting again is only possible while the first scan is all the wall has and nobody has set a boulder on it.";

    /// <summary>The scan's reason after the wall started again; the wall page's line knows such a scan by it.</summary>
    public const string StartedAgainReason = "The wall was started again.";

    /// <summary>The scan's stage after the wall started again.</summary>
    public const string StartedAgainStage = "The wall was started again. Retry uses this scan once more; or upload a new scan.";

    /// <summary>The label of the change-journal batch.</summary>
    public const string StartAgainBatchLabel = "first-scan-start-again";

    public async Task<ScanStartAgain?> GetStartAgainAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        if (await FirstScanAsync(db, wallId, ct) is not { } first)
        {
            return null;
        }

        // A boulder is a wall in use, not something in the way: the settings do not mention starting again any more.
        var stop = await StartAgainStopAsync(db, wallId, first, ct);
        return stop == StartAgainStops.Boulder ? null : await DescribeStartAgainAsync(db, wallId, first, stop, ct);
    }

    public async Task StartAgainAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        await CaptureImportLocks.RunAsync(scanId, async () =>
        {
            await TakeFirstScanBackAsync(db, wallId, scanId, ct);
            return true;
        }, ct);
    }

    // Under the lock of the scan being started or started again.
    private async Task TakeFirstScanBackAsync(BlocwerkDbContext db, Guid wallId, Guid scanId, CancellationToken ct)
    {
        using var holdWrite = await WallHoldWriteLock.AcquireAsync(wallId, ct: ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await WallVersionLock.TakeAsync(db, wallId, ct);
        if (await FirstScanAsync(db, wallId, ct) is not { } first || first.ScanId != scanId)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, StartAgainRefusal);
        }

        if (await StartAgainStopAsync(db, wallId, first, ct) is { } stop)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, stop);
        }

        var trained = await TrainingWallConsents.TakeBackPanelsAsync(db, wallId, [.. first.Panels], DateTimeOffset.UtcNow, ct);
        await TakeBackAsync(db, wallId, first, ct);
        await transaction.CommitAsync(ct);
        trainingFiles?.TryDelete(trained);
        logger.LogInformation("Wall {WallId} started again by {UserId}: scan {ScanId} taken back", wallId, db.CurrentUserId, scanId);
    }

    /// <summary>
    /// A first model that was confirmed, but whose photos and holds never came onto the wall (the result was lost on the
    /// way): an update job on it would be refused for having no holds to be placed by, so the wall could not go on. It is
    /// taken back as "start again" does, and the start makes a first model once more. True when it was. Only for the scan
    /// that made it, and not while its result is kept: that result can still be imported onto the model.
    /// </summary>
    private async Task<bool> TakeBackUnfilledModelAsync(BlocwerkDbContext db, WallCapture capture, WallGeometryModel model, CancellationToken ct)
    {
        var wallId = capture.WallId;
        var wallMarkers = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.GlyphsEnabled).FirstAsync(ct);
        // With creating switched off there is no new first model to make, so the confirmed one stays.
        if (!(uploadOptions?.CreateEnabled ?? false)
            || ScanJobPlacement.ByMarkers(wallMarkers, ScanJobModel.Read(model.Json))
            || await FirstScanAsync(db, wallId, ct) is not { Recorded: true, Panels.Count: 0, Holds.Count: 0 } first
            || first.ScanId != capture.Id
            || await ReusableJobAsync(db, files, capture.Id, capture.Status, model, ct) is not null
            || await StartAgainStopAsync(db, wallId, first, ct) is not null)
        {
            return false;
        }

        await TakeFirstScanBackAsync(db, wallId, first.ScanId, ct);
        return true;
    }

    private async Task<ScanStartAgain> DescribeStartAgainAsync(
        BlocwerkDbContext db, Guid wallId, FirstScanContent first, string? stop, CancellationToken ct)
    {
        var angle = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.Angle).FirstAsync(ct);
        return new ScanStartAgain(
            first.ScanId,
            await db.WallPanels.CountAsync(p => p.WallId == wallId && p.Photo != null, ct),
            await db.Holds.CountAsync(h => h.WallId == wallId, ct),
            AngleBefore(first.ScanId, first.JobId, angle),
            stop);
    }

    /// <summary>The angle typed before the model was confirmed, unless somebody changed the confirmed one since.</summary>
    private int? AngleBefore(Guid scanId, Guid jobId, int now) =>
        new ScanJobFiles(files).RecordedAngles(scanId, jobId) is { } angles && angles.Confirmed == now ? angles.Before : null;

    private async Task TakeBackAsync(BlocwerkDbContext db, Guid wallId, FirstScanContent first, CancellationToken ct)
    {
        using var feedScope = FeedScope.Begin(wallId, StartAgainBatchLabel);
        using var batch = journal?.BeginBatch(StartAgainBatchLabel, ChangeJournalScopeKind.Wall, wallId);

        // By the scan's own ids, not everything on the wall: what the check did not know of is never deleted.
        var holds = await db.Holds.Where(h => h.WallId == wallId && first.Holds.Contains(h.Id)).ToListAsync(ct);
        await HoldDeletion.PrepareHoldsForDeleteAsync(db, holds.Select(h => h.Id).ToList(), HoldDeleteBoulderPolicy.LeaveUntouched, ct: ct);
        db.Holds.RemoveRange(holds);
        db.WallPanels.RemoveRange(await db.WallPanels.Where(p => p.WallId == wallId && first.Panels.Contains(p.Id)).ToListAsync(ct));
        db.WallLookOverFindings.RemoveRange(await db.WallLookOverFindings.Where(f => f.WallId == wallId).ToListAsync(ct));

        // Kept as the wall's history, under a source no later proposal of the same job is taken for.
        var model = await db.WallGeometryModels.FirstAsync(m => m.Id == first.ModelId, ct);
        (model.IsActive, model.RetiredAt, model.Source) = (false, DateTimeOffset.UtcNow, ScanResultImporter.StartedAgainSource(model.Source));

        // Any segment the confirmed model did not make stays, and only loses what the model measured.
        var made = new ScanJobFiles(files).RecordedSegments(first.ScanId, first.JobId);
        var segments = (await db.WallSegments.Where(s => s.WallId == wallId).ToListAsync(ct)).ToLookup(s => made.Contains(s.Id));
        db.WallSegments.RemoveRange(segments[true]);
        WallGeometrySummary.ClearMeasured(segments[false].ToList());

        await EmptyWallAsync(db, wallId, first, ct);
        await ReturnScanAsync(db, first, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task EmptyWallAsync(BlocwerkDbContext db, Guid wallId, FirstScanContent first, CancellationToken ct)
    {
        var wall = await db.Walls.IgnoreQueryFilters().FirstAsync(w => w.Id == wallId, ct);
        wall.Angle = AngleBefore(first.ScanId, first.JobId, wall.Angle) ?? wall.Angle;
        (wall.Photo, wall.PhotoContentType, wall.PhotoSha256) = (null, null, null);

        // Generation 0 again: the next scan is the wall's first once more.
        (wall.CurrentGeneration, wall.KeptHoldsGeneration, wall.LinksFinalizedGeneration, wall.LastResetAt) = (0, null, null, null);
        (wall.LookOverPendingSince, wall.LookOverGeneration, wall.LookOverCompletedAt, wall.LookOverCompletedByUserId) = (null, null, null, null);
    }

    /// <summary>The scan can be tried again: its kept result, or a new run when other photos are chosen.</summary>
    private static async Task ReturnScanAsync(BlocwerkDbContext db, FirstScanContent first, CancellationToken ct)
    {
        // A job that still counts as installed would not be imported again.
        (await db.GpuJobs.FirstAsync(j => j.Id == first.JobId, ct)).InstalledAt = null;
        var capture = await db.WallCaptures.FirstAsync(c => c.Id == first.ScanId, ct);
        (capture.Status, capture.Stage, capture.Error) = (WallCaptureStatus.ProcessingFailed, StartedAgainStage, StartedAgainReason);
    }
}
