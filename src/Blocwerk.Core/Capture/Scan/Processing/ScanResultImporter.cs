// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Turns a scan job's delivered result into the wall's update (<c>docs/scan-processing.md</c>, "After the check"): unpacks
/// and checks the zip again, then imports it through the real update services acting as the admin who started the job
/// (<see cref="IWallRefreshActorFactory"/>), never as the wall's owner. Refused when that admin no longer administers the
/// wall or the wall's model changed; another open update fails the scan but keeps the result for a retry. Runs under the
/// scan's lock; importing an imported scan again changes nothing.
/// </summary>
public sealed partial class ScanResultImporter(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICaptureFileStore files,
    IWallRefreshActorFactory actors,
    ScanUpdateImporter importer,
    ILogger<ScanResultImporter> logger,
    IPushNotificationService? push = null)
{
    public const string ImportingStage = "Preparing the update";
    public const string ImportedStage = "Update ready for review";

    /// <summary>The stage of a new wall's first scan: its photos and holds go onto the wall without a review.</summary>
    public const string FirstImportedStage = "Used to set up this wall";

    /// <summary>The scan's stage while the 3D model it made waits for a person to confirm it.</summary>
    public const string ProposedStage = "3D model ready to confirm";

    /// <summary>Why a result is not imported as an administrator of the installation who does not administer the wall.</summary>
    public const string ImportNeedsWallAdmin = "An admin of this wall has to bring the scan's result in.";

    private readonly ScanJobFiles jobFiles = new(files);

    /// <summary>
    /// Imports the delivered result of scan job <paramref name="jobId"/>, acting as <paramref name="actingUserId"/> when given
    /// (the admin who retries or uploads by hand; recorded as the job's <c>requestedBy</c>), else as the admin who started it.
    /// </summary>
    public async Task<ScanImportOutcome> ImportAsync(Guid jobId, CancellationToken ct, Guid? actingUserId = null)
    {
        Guid scanId;
        await using (var db = await dbContextFactory.CreateDbContextAsync(ct))
        {
            scanId = await db.GpuJobs.IgnoreQueryFilters().Where(j => j.Id == jobId && j.Kind == GpuJobKind.ProcessScan)
                .Select(j => (Guid?)j.CaptureId).FirstOrDefaultAsync(ct)
                ?? throw new ScanUploadException(ScanUploadException.NotFound, "There is no such scan job.");
        }

        try
        {
            return await CaptureImportLocks.RunAsync(scanId, () => ImportLockedAsync(jobId, actingUserId, ct), ct);
        }
        finally
        {
            ScanImportsWaiting.Remove(scanId);
        }
    }

    private async Task<ScanImportOutcome> ImportLockedAsync(Guid jobId, Guid? actingUserId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var job = await db.GpuJobs.IgnoreQueryFilters().FirstAsync(j => j.Id == jobId, ct);
        var capture = await db.WallCaptures.IgnoreQueryFilters().FirstAsync(c => c.Id == job.CaptureId, ct);
        if (capture.Status == WallCaptureStatus.Imported && job.InstalledAt is not null)
        {
            return new ScanImportOutcome(capture.Id, job.Id, capture.Status, capture.Stage, null);
        }

        // A runner's delivery (no acting admin) imports only into a scan still waiting on its job; a failed scan waits for Retry.
        if (actingUserId is null && capture.Status is not (WallCaptureStatus.ProcessingQueued or WallCaptureStatus.Processing or WallCaptureStatus.Importing))
        {
            return new ScanImportOutcome(capture.Id, job.Id, capture.Status, capture.Stage, null);
        }

        if (job is not { Status: GpuJobStatus.Succeeded, ResultPath: { } stored })
        {
            throw new ScanUploadException(ScanUploadException.Conflict, "This scan job has no result to import.");
        }

        var wasProposed = capture.Status == WallCaptureStatus.ModelProposed;
        capture.Status = WallCaptureStatus.Importing;
        capture.Stage = ImportingStage;
        capture.Error = null;
        await db.SaveChangesAsync(ct);
        var folder = jobFiles.UnpackFolder(capture.Id, job.Id);
        try
        {
            var (refreshId, asks, placement) = await RunImportAsync(db, job, stored, folder, actingUserId, wasProposed, ct);
            await KeepPlacementAsync(db, capture.Id, placement, ct);
            if (refreshId is null)
            {
                return await ProposedAsync(db, capture, job, wasProposed, asks);
            }

            capture.Status = WallCaptureStatus.Imported;
            capture.Stage = await WallFirstSetup.IsFirstSetupAsync(db, job.WallId) ? FirstImportedStage : ImportedStage;
            job.InstalledAt = DateTimeOffset.UtcNow;
            job.Error = null;
            await db.SaveChangesAsync(CancellationToken.None);
            jobFiles.RecordRun(capture.Id, job.Id, refreshId.Value);
            logger.LogInformation("Scan {ScanId}: result of job {JobId} imported, update run {RefreshId}", capture.Id, job.Id, refreshId);
            return new ScanImportOutcome(capture.Id, job.Id, capture.Status, capture.Stage, refreshId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Anything (a malformed file the importer trips over included) fails the scan with its reason: it never stays
            // Importing, which would block the wall's other scans. A cancelled import is reset by the sweep.
            await FailAsync(db, capture, job, stored, ex);
            if (push is not null && await WallFirstSetup.IsFirstSetupAsync(db, job.WallId))
            {
                await push.NotifyFirstScanFailedAsync(job.WallId, jobFiles.Read(job).RequestedBy);
            }

            return new ScanImportOutcome(capture.Id, job.Id, capture.Status, capture.Stage, null);
        }
        finally
        {
            ScanJobFiles.Drop(folder);
        }
    }

    /// <summary>
    /// The update run the result opened (null when it proposed the wall's first model instead, and then why a person is
    /// asked), and the result's placement report.
    /// </summary>
    private async Task<(Guid? RefreshId, IReadOnlyList<ScanAskReason> Asks, ScanPlacementReport? Placement)> RunImportAsync(
        BlocwerkDbContext db, GpuJob job, string stored, string folder, Guid? actingUserId, bool wasProposed, CancellationToken ct)
    {
        var document = jobFiles.Read(job);
        if (actingUserId is { } acting && acting != document.RequestedBy)
        {
            document = document with { RequestedBy = acting };
            jobFiles.Keep(document);
        }

        var propose = await EnsureStillValidAsync(db, job, document, ct);
        var path = files.ResolvePhysicalPath(stored) is { } p && File.Exists(p) ? p : throw new InvalidDataException("The result file is gone.");
        var result = await ScanResultUnpacker.UnpackAsync(path, folder, document, ct);
        if (propose)
        {
            var made = ScanCreatedModel.Read(folder);
            var asks = await GoOnByItselfAsync(job, document, made, wasProposed, ct);
            if (asks.Count > 0)
            {
                await ProposeAsync(db, job, made, document.RequestedBy, ct);
                return (null, asks, result.Placement);
            }
        }

        var photos = document.Photos.ToDictionary(p => p.Name, p => (p.Col, p.Row), StringComparer.Ordinal);
        await using var scope = await actors.CreateAsync(document.RequestedBy, ct);
        // This import holds the scan's lock for its whole run (the stuck-import sweep reads it); the cloud store must not take
        // it again.
        var refreshId = await importer.ImportAsync(job.WallId, folder, photos, scope.Actors.BigUpdate, document.RequestedBy, ct, heldScanLock: job.CaptureId);
        return (refreshId, [], result.Placement);
    }

    /// <summary>
    /// Keeps the imported result's placement report with the scan, saved with the scan's new state; a result without one
    /// (an older runner) clears what an earlier result left.
    /// </summary>
    private static async Task KeepPlacementAsync(BlocwerkDbContext db, Guid scanId, ScanPlacementReport? placement, CancellationToken ct)
    {
        if (await db.WallScans.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.CaptureId == scanId, ct) is { } scan)
        {
            scan.PlacementJson = placement?.ToJson();
        }
    }

    /// <summary>
    /// The admin who started the job still administers the wall, and the wall's active model is still the job's. A create
    /// job's result is proposed as the wall's first model while the wall has none (true), and imported as an update once a
    /// person confirmed that proposal (its model is then the active one).
    /// </summary>
    private static async Task<bool> EnsureStillValidAsync(BlocwerkDbContext db, GpuJob job, ScanJobDocument document, CancellationToken ct)
    {
        var wallId = job.WallId;
        var wallAdmin = await WallAdminGuard.IsWallAdminAsync(db, wallId, document.RequestedBy, ct);
        if (!(wallAdmin
              || await AppAdminGuard.IsAppAdminAsync(db, document.RequestedBy, ct)))
        {
            throw new UserFacingException("The admin who started processing no longer administers this wall; an admin of the wall should process the scan again.");
        }

        var model = await db.WallGeometryModels.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive, ct);
        if (model is not null && !wallAdmin)
        {
            // The update's own services take the wall's admins only.
            throw new UserFacingException(ImportNeedsWallAdmin);
        }

        if (document.IsCreate)
        {
            return model is null
                ? await EnsureNoOtherProposalAsync(db, job, ct)
                : model.Source == ProposalSource(job.Id)
                    ? false
                    : throw new UserFacingException(GotAModelRefusal);
        }

        if (model is null || model.Id != document.ModelId || ScanJobBundle.ModelSha256(model.Json) != document.ModelSha256)
        {
            throw new UserFacingException("The wall's 3D model changed since processing started; process the scan again.");
        }

        return false;
    }
}
