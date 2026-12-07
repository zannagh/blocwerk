// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Scan jobs (<see cref="GpuJobKind.ProcessScan"/>): a received iPhone scan processed into a wall update on the wall's own
/// runner (<c>docs/scan-processing.md</c>). Their scan's state follows the job.
/// </summary>
public sealed partial class GpuJobQueue
{
    /// <summary>The line of a scan whose import was interrupted.</summary>
    internal const string InterruptedStage = "Processing failed: the import was interrupted. The result is kept: Retry imports it again.";

    /// <summary>
    /// Readies a scan job to be queued by the caller's own save, in one transaction with its scan's state (so a failure
    /// never leaves a job on a scan that does not say so). Call <see cref="WakeRunners"/> after the save.
    /// </summary>
    public GpuJob PrepareScanJob(GpuJob job)
    {
        job.Status = GpuJobStatus.Queued;
        job.CreatedAt = Now;
        job.Stage = "waiting for a 3D runner";
        return job;
    }

    /// <summary>Wakes the runners waiting in a claim (a job was queued outside <see cref="EnqueueAsync"/>).</summary>
    public void WakeRunners() => signal.Pulse();

    /// <summary>
    /// A scan job that ended for good (failed, cancelled, expired): its scan, while it still waits on processing, fails with
    /// the reason, and keeps its files for a retry.
    /// </summary>
    private async Task ScanJobEndedAsync(BlocwerkDbContext db, GpuJob job, string reason, CancellationToken ct)
    {
        var stage = Clip($"Processing failed: {reason}", 200);
        var changed = await db.WallCaptures
            .Where(c => c.Id == job.CaptureId
                        && (c.Status == WallCaptureStatus.ProcessingQueued || c.Status == WallCaptureStatus.Processing))
            .ExecuteUpdateAsync(
                s => s.SetProperty(c => c.Status, WallCaptureStatus.ProcessingFailed)
                    .SetProperty(c => c.Stage, stage)
                    .SetProperty(c => c.Error, Clip(reason, 2048)),
                ct);
        if (changed > 0)
        {
            logger.LogInformation("Scan {ScanId}: processing job {JobId} ended: {Reason}", job.CaptureId, job.Id, reason);
        }
    }

    /// <summary>
    /// Takes a result for a scan job that no runner holds (an admin uploaded it by hand): the job is delivered with it, any
    /// earlier result goes. False when a runner claimed the job meanwhile.
    /// </summary>
    public async Task<bool> TakeScanResultAsync(Guid jobId, string stored, long bytes, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var before = await db.GpuJobs.AsNoTracking().Where(j => j.Id == jobId).Select(j => j.ResultPath).FirstOrDefaultAsync(ct);
        var now = Now;
        var taken = await db.GpuJobs
            .Where(j => j.Id == jobId && j.Kind == GpuJobKind.ProcessScan && j.Status != GpuJobStatus.Claimed && j.Status != GpuJobStatus.Running)
            .ExecuteUpdateAsync(
                s => s.SetProperty(j => j.Status, GpuJobStatus.Succeeded)
                    .SetProperty(j => j.ResultPath, stored)
                    .SetProperty(j => j.ResultBytes, bytes)
                    .SetProperty(j => j.ResultFormat, "zip")
                    .SetProperty(j => j.CompletedAt, now)
                    .SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(j => j.InstalledAt, (DateTimeOffset?)null)
                    .SetProperty(j => j.ClaimedByRunnerId, (Guid?)null)
                    .SetProperty(j => j.ClaimToken, (string?)null)
                    .SetProperty(j => j.Stage, "result uploaded by hand")
                    .SetProperty(j => j.Error, (string?)null),
                ct);
        if (taken == 0)
        {
            return false;
        }

        if (before is not null && before != stored)
        {
            DeleteQuietly(before, jobId);
        }

        return true;
    }

    /// <summary>
    /// Scans left Importing with no import running (the server stopped mid-import, or an import was cancelled): failed with
    /// that reason, their result kept for Retry. Runs with every sweep, the first at startup; a running import holds the
    /// scan's lock, a handed-off one waits in <c>ScanImportsWaiting</c>; both are left alone.
    /// </summary>
    internal async Task ResetStuckScanImportsAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var importing = await db.WallCaptures.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.GeometryMode == WallCaptureGeometryMode.Device && c.Status == WallCaptureStatus.Importing)
            .Select(c => c.Id).ToListAsync(ct);
        foreach (var scanId in importing.Where(id => !Capture.Replay.CaptureImportLocks.Has(id) && !Capture.Scan.Processing.ScanImportsWaiting.Has(id)))
        {
            var reset = await db.WallCaptures.IgnoreQueryFilters()
                .Where(c => c.Id == scanId && c.Status == WallCaptureStatus.Importing)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(c => c.Status, WallCaptureStatus.ProcessingFailed)
                        .SetProperty(c => c.Stage, InterruptedStage)
                        .SetProperty(c => c.Error, "the import was interrupted"),
                    ct);
            if (reset > 0)
            {
                logger.LogWarning("Scan {ScanId}: its import was interrupted; marked failed, the result is kept", scanId);
            }
        }
    }
}
