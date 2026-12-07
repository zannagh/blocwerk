// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>An admin's upload or Retry: the scan says Importing at once, the import itself runs in the background.</summary>
public sealed partial class ScanResultImporter
{
    /// <summary>
    /// Offers job <paramref name="jobId"/>'s delivered result to <see cref="ScanResultImportWorker"/>, to be imported as
    /// <paramref name="actingUserId"/> (recorded as the job's <c>requestedBy</c>, which the worker's import acts as).
    /// </summary>
    internal async Task<ScanImportOutcome> HandOffAsync(Guid jobId, Guid actingUserId, ScanResultHandoff handoff)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var job = await db.GpuJobs.IgnoreQueryFilters().AsNoTracking().FirstAsync(j => j.Id == jobId);
        var capture = await db.WallCaptures.IgnoreQueryFilters().FirstAsync(c => c.Id == job.CaptureId);
        jobFiles.Keep(jobFiles.Read(job) with { RequestedBy = actingUserId });
        ScanImportsWaiting.Add(capture.Id);
        capture.Status = WallCaptureStatus.Importing;
        capture.Stage = ImportingStage;
        capture.Error = null;
        await db.SaveChangesAsync();
        handoff.Offer(jobId);
        return new ScanImportOutcome(capture.Id, job.Id, capture.Status, capture.Stage, null);
    }
}
