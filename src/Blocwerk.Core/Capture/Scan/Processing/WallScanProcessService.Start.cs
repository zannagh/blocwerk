// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Jobs.Priority;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Start: the job's bundle (<c>job.json</c> and the active model) is written, then the job and the scan's new state are
/// saved together in one transaction, so neither exists without the other. On a wall without an active model the job is a
/// create job (<see cref="ScanJobDocument.IsCreate"/>): no model, no holds, and only a runner that makes a wall's first
/// model from a scan takes it.
/// </summary>
public sealed partial class WallScanProcessService
{
    private const string ModelMovedRefusal = "The wall's 3D model changed just now. Start the processing again.";

    /// <summary>Tests only: runs just before the job and the scan's state are saved.</summary>
    internal Func<Task>? BeforeSave { get; set; }

    public async Task<Guid> StartAsync(Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct) =>
        (await StartCoreAsync(wallId, scanId, photos, ct)).JobId;

    public async Task<ScanStartOutcome> StartWithRunnerAsync(
        Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct)
    {
        var started = await StartCoreAsync(wallId, scanId, photos, ct);
        if (started.Reimport)
        {
            return new ScanStartOutcome(started.JobId, null);
        }

        try
        {
            return new ScanStartOutcome(started.JobId, await RunnerAvailabilityAsync(wallId, ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Scan {ScanId} on wall {WallId}: the job {JobId} is queued, but the runner notice could not be read", scanId, wallId, started.JobId);
            return new ScanStartOutcome(started.JobId, null);
        }
    }

    private async Task<(Guid JobId, bool Reimport)> StartCoreAsync(
        Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct)
    {
        var db = await OpenForAdminAsync(wallId, ct);
        (Guid JobId, bool Reimport) started;
        var actingUserId = db.CurrentUserId;
        await using (db)
        {
            started = await CaptureImportLocks.RunAsync(scanId, () => StartLockedAsync(db, wallId, scanId, photos, ct), ct);
        }

        if (started.Reimport)
        {
            await ImportResultAsync(started.JobId, actingUserId);
        }

        return started;
    }

    private async Task<(Guid JobId, bool Reimport)> StartLockedAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct)
    {
        var (capture, manifest) = await LoadAsync(db, wallId, scanId, ct);
        if (await OwnRunners.OwnRunnersOnlyWalls.HasHoldsToFindAsync(db, wallId, ct))
        {
            throw new ScanUploadException(ScanUploadException.Conflict, OwnRunners.OwnRunnersOnlyException.NoPhoneScanStart);
        }

        var model = await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive, ct);
        if (await BlockedAsync(db, capture, model is not null, ct) is { } reason)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, reason);
        }

        if (await KeptResultAsync(db, capture, model, manifest, photos, ct) is { } kept)
        {
            logger.LogInformation("Scan {ScanId} on wall {WallId}: {What} imports the kept result of job {JobId}", scanId, wallId, capture.Status, kept);
            await ReopenKeptAsync(db, capture, kept, model?.Id, ct);
            return (kept, true);
        }

        if (RawGone(files, scanId))
        {
            throw new ScanUploadException(ScanUploadException.Conflict, RawGoneRefusal);
        }

        // A new run for an imported scan only gets here when its update was discarded (BlockedAsync refuses any other).
        var chosen = ScanJobPhotos.Choose(manifest, photos);
        await EnsurePhotosFitPanelsAsync(db, wallId, chosen, ct);
        if (model is not null && await TakeBackUnfilledModelAsync(db, capture, model, ct))
        {
            model = null;
        }

        var job = model is null
            ? await BuildCreateJobAsync(db, wallId, scanId, chosen, ct)
            : await BuildJobAsync(db, wallId, scanId, model, chosen, ct);
        try
        {
            using var asked = JobAsker.Begin(db.CurrentUserId);
            db.GpuJobs.Add(await queue.PrepareScanJobAsync(db, job, ct));
            capture.Status = WallCaptureStatus.ProcessingQueued;
            capture.Stage = QueuedStage;
            capture.Error = null;
            if (BeforeSave is not null)
            {
                await BeforeSave();
            }

            await using var transaction = await WallStartLock.HoldAsync(db, wallId, ct);
            if (!await WallStartLock.StillActiveAsync(db, wallId, model?.Id, ct))
            {
                throw new ScanUploadException(ScanUploadException.Conflict, ModelMovedRefusal);
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            files.Delete(job.BundlePath);
            throw;
        }

        queue.WakeRunners();
        logger.LogInformation(
            "Scan {ScanId} on wall {WallId}: processing queued as GPU job {JobId} by user {UserId} ({Photos} photos, model {ModelId})",
            scanId, wallId, job.Id, db.CurrentUserId, chosen.Count, model?.Id.ToString() ?? "none: creates the first");
        return (job.Id, false);
    }

    /// <summary>The job whose kept result is imported again (<see cref="ReusableJobAsync"/>) with these photos, or null.</summary>
    private async Task<Guid?> KeptResultAsync(
        BlocwerkDbContext db, WallCapture capture, WallGeometryModel? model, ScanManifest manifest, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct)
    {
        if (resultImporter is null || await ReusableJobAsync(db, files, capture.Id, capture.Status, model, ct) is not { } kept)
        {
            return null;
        }

        return photos is null || SamePhotos(ScanJobPhotos.Choose(manifest, photos), kept.Document.Photos) ? kept.JobId : null;
    }

    /// <summary>
    /// The job of a failed scan whose checked result is still kept (its import failed, not its run), or of an imported scan
    /// whose update was discarded (checked by the caller), when the wall's model (for a create job: still none, or the model it
    /// proposed) is still the job's; null when a new run is needed.
    /// </summary>
    private static async Task<(Guid JobId, ScanJobDocument Document)?> ReusableJobAsync(
        BlocwerkDbContext db, ICaptureFileStore files, Guid scanId, WallCaptureStatus status, WallGeometryModel? model, CancellationToken ct)
    {
        if (status is not (WallCaptureStatus.ProcessingFailed or WallCaptureStatus.Imported)
            || await LatestJobAsync(db, scanId, ct) is not { Status: GpuJobStatus.Succeeded, ResultPath: not null } job
            || (job.InstalledAt is not null && status != WallCaptureStatus.Imported))
        {
            return null;
        }

        try
        {
            var document = new ScanJobFiles(files).Read(job);
            var sameModel = model is null
                ? document.IsCreate
                : document.IsCreate ? model.Source == ScanResultImporter.ProposalSource(job.Id)
                : document.ModelId == model.Id && document.ModelSha256 == ScanJobBundle.ModelSha256(model.Json);
            return sameModel ? (job.Id, document) : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The same uploaded photos on the same panels; a job from before the numbered names compares by the uploaded ones.</summary>
    private static bool SamePhotos(IReadOnlyList<ScanJobPhoto> chosen, IReadOnlyList<ScanJobPhoto> jobs) =>
        chosen.Select(p => (p.Uploaded, p.Col, p.Row)).SequenceEqual(jobs.Select(p => (p.Uploaded, p.Col, p.Row)));

    /// <summary>
    /// The job with its bundle written to the store (not saved yet). Refused up front when it would be placed by holds
    /// and the wall has too few of them for that.
    /// </summary>
    private async Task<GpuJob> BuildJobAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, WallGeometryModel model, IReadOnlyList<ScanJobPhoto> photos, CancellationToken ct)
    {
        var wallMarkers = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.GlyphsEnabled).FirstAsync(ct);
        var holds = await ScanJobHolds.LoadAsync(db, wallId, ct);
        var read = ScanJobModel.Read(model.Json);
        var byMarkers = ScanJobPlacement.ByMarkers(wallMarkers, read);
        if (!byMarkers && ScanJobPlacement.HoldsRefusal(wallMarkers, read, holds) is { } refusal)
        {
            throw new ScanUploadException(ScanUploadException.Conflict, refusal);
        }

        var jobId = Guid.NewGuid();
        var document = new ScanJobDocument(
            jobId, scanId, wallId, model.Id, ScanJobBundle.ModelSha256(model.Json), photos, db.CurrentUserId, DateTimeOffset.UtcNow,
            byMarkers, wallMarkers, holds);
        return await StoreJobAsync(document, model.Json, model.Id, ct);
    }

    /// <summary>A create job for a wall without a model, with its bundle (<c>job.json</c> alone) written to the store.</summary>
    private async Task<GpuJob> BuildCreateJobAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, IReadOnlyList<ScanJobPhoto> photos, CancellationToken ct)
    {
        var document = ScanJobDocument.Create(Guid.NewGuid(), scanId, wallId, photos, db.CurrentUserId, DateTimeOffset.UtcNow);
        return await StoreJobAsync(document, null, Guid.Empty, ct);
    }

    /// <summary>
    /// Writes the job's bundle, keeps its <c>job.json</c> with the scan and answers the job (not saved yet). A create job has
    /// no model: its <see cref="GpuJob.GeometryModelId"/> is empty, which is what keeps it from runners that cannot create.
    /// </summary>
    private async Task<GpuJob> StoreJobAsync(ScanJobDocument document, string? modelJson, Guid modelId, CancellationToken ct)
    {
        var (stored, bytes, sha) = await ScanJobBundle.StoreAsync(files, document, modelJson, ct);
        new ScanJobFiles(files).Keep(document);
        return new GpuJob
        {
            Id = document.JobId,
            WallId = document.WallId,
            CaptureId = document.ScanId,
            GeometryModelId = modelId,
            Kind = GpuJobKind.ProcessScan,

            // Any runner's quality cap takes it; the quality means nothing to a scan.
            Quality = SplatQuality.Draft,
            BundlePath = stored,
            BundleBytes = bytes,
            BundleSha256 = sha,
            PreparedPath = stored,
        };
    }
}
