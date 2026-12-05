// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Start: the job's bundle (<c>job.json</c> and the active model) is written and the job queued.</summary>
public sealed partial class WallScanProcessService
{
    public async Task<Guid> StartAsync(Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct)
    {
        var db = await OpenForAdminAsync(wallId, ct);
        await using (db)
        {
            return await CaptureImportLocks.RunAsync(scanId, () => StartLockedAsync(db, wallId, scanId, photos, ct), ct);
        }
    }

    private async Task<Guid> StartLockedAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct)
    {
        var (capture, manifest) = await LoadAsync(db, wallId, scanId, ct);
        var model = await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive, ct);
        if (Blocked(capture.Status, model is not null, await HasOpenUpdateAsync(db, wallId, ct)) is { } reason)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, reason);
        }

        var chosen = ScanJobPhotos.Choose(manifest, photos);
        var job = await QueueJobAsync(wallId, scanId, model!, chosen, db.CurrentUserId, ct);
        capture.Status = WallCaptureStatus.ProcessingQueued;
        capture.Stage = QueuedStage;
        capture.Error = null;
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "Scan {ScanId} on wall {WallId}: processing queued as GPU job {JobId} by user {UserId} ({Photos} photos, model {ModelId})",
            scanId, wallId, job.Id, db.CurrentUserId, chosen.Count, model!.Id);
        return job.Id;
    }

    private async Task<GpuJob> QueueJobAsync(
        Guid wallId, Guid scanId, WallGeometryModel model, IReadOnlyList<ScanJobPhoto> photos, Guid userId, CancellationToken ct)
    {
        var jobId = Guid.NewGuid();
        var document = new ScanJobDocument(
            jobId, scanId, wallId, model.Id, ScanJobBundle.ModelSha256(model.Json), photos, userId, DateTimeOffset.UtcNow);
        var (stored, bytes, sha) = await ScanJobBundle.StoreAsync(files, document, model.Json, ct);
        try
        {
            return await queue.EnqueueAsync(
                new GpuJob
                {
                    Id = jobId,
                    WallId = wallId,
                    CaptureId = scanId,
                    GeometryModelId = model.Id,
                    Kind = GpuJobKind.ProcessScan,
                    BundlePath = stored,
                    BundleBytes = bytes,
                    BundleSha256 = sha,
                    PreparedPath = stored,
                },
                ct);
        }
        catch
        {
            files.Delete(stored);
            throw;
        }
    }
}
