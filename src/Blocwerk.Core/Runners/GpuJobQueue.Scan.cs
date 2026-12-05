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
}
