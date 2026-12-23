// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A result packed by hand (<c>docs/scan-processing.md</c>, "Admin routes"): uploaded by a wall admin for the scan's current
/// job, checked like a runner's (a new wall's model too, so that the reason is in the answer), then imported. And the job's bundle, to run the pipeline by hand.
/// </summary>
public sealed partial class WallScanProcessService
{
    public async Task<(string Path, Guid JobId)> JobBundleAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        _ = await LoadAsync(db, wallId, scanId, ct);
        var job = await LatestJobAsync(db, scanId, ct)
                  ?? throw new ScanUploadException(ScanUploadException.NotFound, "This scan has no processing job; start processing first.");
        var path = files.ResolvePhysicalPath(job.BundlePath);
        return path is not null && File.Exists(path)
            ? (path, job.Id)
            : throw new ScanUploadException(ScanUploadException.NotFound, "The job's bundle is gone; start processing again.");
    }

    public async Task<ScanImportOutcome> UploadResultAsync(Guid wallId, Guid scanId, Stream body, CancellationToken ct)
    {
        var (job, document, uploader) = await JobForUploadAsync(wallId, scanId, ct);
        string stored;
        try
        {
            stored = await files.SaveStreamAsync(body, ".zip", ScanResultNames.MaxZipBytes, ct);
        }
        catch (CaptureFileTooLargeException)
        {
            throw new ScanUploadException(ScanUploadException.TooLarge, "The result is larger than 2 GB.");
        }

        await CheckUploadAsync(stored, job, document, ct);
        var bytes = new FileInfo(files.ResolvePhysicalPath(stored)!).Length;
        if (!await queue.TakeScanResultAsync(job.Id, stored, bytes, CancellationToken.None))
        {
            files.Delete(stored);
            throw new ScanUploadException(ScanUploadException.Conflict, "A 3D runner took this scan's job meanwhile; wait for its result.");
        }

        logger.LogInformation("Scan {ScanId} on wall {WallId}: result for job {JobId} uploaded by hand ({Bytes} bytes)", scanId, wallId, job.Id, bytes);
        return await ImportResultAsync(job.Id, uploader);
    }

    /// <summary>
    /// The import takes minutes, longer than a proxy keeps a quiet request: it is handed to <see cref="ScanResultImportWorker"/>
    /// and the caller is answered at once. A host without the worker imports here.
    /// </summary>
    private Task<ScanImportOutcome> ImportResultAsync(Guid jobId, Guid actingUserId) =>
        resultHandoff is null
            ? Importer().ImportAsync(jobId, CancellationToken.None, actingUserId)
            : Importer().HandOffAsync(jobId, actingUserId, resultHandoff);

    /// <summary>The scan's current job and its <c>job.json</c>, when a result may be uploaded for it.</summary>
    private async Task<(GpuJob Job, ScanJobDocument Document, Guid Uploader)> JobForUploadAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        var (capture, _) = await LoadAsync(db, wallId, scanId, ct);
        if (capture.Status is not (WallCaptureStatus.ProcessingQueued or WallCaptureStatus.ProcessingFailed))
        {
            throw new ScanUploadException(
                ScanUploadException.Conflict,
                capture.Status == WallCaptureStatus.Received ? "Start processing first; the result is checked against that job." : "This scan does not take a result now.");
        }

        var job = await LatestJobAsync(db, scanId, ct)
                  ?? throw new ScanUploadException(ScanUploadException.Conflict, "Start processing first; the result is checked against that job.");
        if (job.Status is GpuJobStatus.Claimed or GpuJobStatus.Running)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, "A 3D runner is processing this scan right now; wait for its result.");
        }

        try
        {
            return (job, new ScanJobFiles(files).Read(job), db.CurrentUserId);
        }
        catch (InvalidDataException)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, "This scan's job can no longer be read; start processing again.");
        }
    }

    /// <summary>Unpacks the upload once to check it; a refusal deletes it and answers 422 with the reason.</summary>
    private async Task CheckUploadAsync(string stored, GpuJob job, ScanJobDocument document, CancellationToken ct)
    {
        var folder = new ScanJobFiles(files).UnpackFolder(job.CaptureId, job.Id);
        try
        {
            await ScanResultUnpacker.UnpackAsync(files.ResolvePhysicalPath(stored)!, folder, document, ct);
            if (document.IsCreate)
            {
                _ = ScanCreatedModel.Read(folder);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException)
        {
            files.Delete(stored);
            throw new ScanUploadException(ScanUploadException.Unprocessable, $"The result was refused: {ex.Message}");
        }
        catch
        {
            files.Delete(stored);
            throw;
        }
        finally
        {
            ScanJobFiles.Drop(folder);
        }
    }

    private ScanResultImporter Importer() =>
        resultImporter ?? throw new InvalidOperationException("Scan results cannot be imported on this server.");
}
