// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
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

    private async Task FailAsync(BlocwerkDbContext db, WallCapture capture, GpuJob job, Exception ex)
    {
        var refused = ex is InvalidDataException;
        var reason = refused ? $"the result was refused: {ex.Message}" : ex.Message;
        var dropped = refused ? job.ResultPath : null;
        if (refused)
        {
            job.Status = GpuJobStatus.Failed;
            job.Error = Clip(reason, 2048);
            job.ResultPath = null;
        }

        capture.Status = WallCaptureStatus.ProcessingFailed;
        capture.Stage = Clip($"Processing failed: {reason}{(refused ? string.Empty : KeptHint)}", 200);
        capture.Error = Clip(reason, 2048);
        await db.SaveChangesAsync(CancellationToken.None);
        files.Delete(dropped);
        logger.LogWarning("Scan {ScanId}: the result of job {JobId} was not imported: {Reason}", capture.Id, job.Id, reason);
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
