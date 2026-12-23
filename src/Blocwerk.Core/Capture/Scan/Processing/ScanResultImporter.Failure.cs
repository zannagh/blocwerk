// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A failed import: the scan says why. A result the check refused is dropped and its job fails; any other failure (another
/// update open, the model changed, the admin gone) keeps the checked result, so Retry can import it without a new run.
/// </summary>
public sealed partial class ScanResultImporter
{
    /// <summary>Appended to the reason when the result is kept.</summary>
    public const string KeptHint = " The result is kept: Retry imports it again.";

    /// <summary>The reason after any error whose text was not written for people; the log has the error itself.</summary>
    public const string UnexpectedReason = "the import stopped unexpectedly";

    /// <summary>
    /// The reason of a result the check refused. The check itself names files, ids and fields of the result: that is for the log.
    /// </summary>
    public const string RefusedReason = "the scan's result did not pass the checks. " + Runners.RunnerFailureWords.Retry;

    private async Task FailAsync(BlocwerkDbContext db, WallCapture capture, GpuJob job, string stored, Exception ex)
    {
        var refused = ex is InvalidDataException;
        var reason = refused ? RefusedReason
            : WrittenForPeople.Is(ex) ? ex.Message
            : UnexpectedReason;
        db.Entry(job).State = EntityState.Detached;
        capture.Status = WallCaptureStatus.ProcessingFailed;
        capture.Stage = Clip($"Processing failed: {reason}{(refused ? string.Empty : (reason.EndsWith('.') ? string.Empty : ".") + KeptHint)}", 200);
        capture.Error = Clip(reason, 2048);
        await db.SaveChangesAsync(CancellationToken.None);

        // Only the result that was refused goes: a newer one uploaded meanwhile is left alone.
        var error = Clip(reason, 2048);
        if (refused && await db.GpuJobs.Where(j => j.Id == job.Id && j.ResultPath == stored)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(j => j.Status, GpuJobStatus.Failed)
                        .SetProperty(j => j.Error, error)
                        .SetProperty(j => j.ResultPath, (string?)null),
                    CancellationToken.None) > 0)
        {
            files.Delete(stored);
        }

        logger.LogWarning(ex, "Scan {ScanId}: the result of job {JobId} was not imported: {Reason}", capture.Id, job.Id, ex.Message);
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
