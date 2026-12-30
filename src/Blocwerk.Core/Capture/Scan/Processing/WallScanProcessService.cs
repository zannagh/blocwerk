// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Starting a received scan's processing (<see cref="IWallScanProcessService"/>). Only the wall's owner and admins and
/// administrators of the installation may; moderators upload scans but do not start them. Changes of the scan run under
/// its <see cref="CaptureImportLocks"/> lock, like the upload's.
/// </summary>
public sealed partial class WallScanProcessService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    ICaptureFileStore files,
    GpuJobQueue queue,
    ILogger<WallScanProcessService> logger,
    IKioskContext? kioskContext = null,
    ScanUploadOptions? uploadOptions = null,
    ScanResultImporter? resultImporter = null,
    ScanResultHandoff? resultHandoff = null,
    IChangeJournal? journal = null,
    TrainingFileStore? trainingFiles = null) : IWallScanProcessService
{
    /// <summary>The scan's stage while its job waits.</summary>
    public const string QueuedStage = "Waiting for the wall's 3D runner to process it";

    /// <summary>The scan's stage while its kept result is imported again.</summary>
    public const string ReimportStage = "Importing the kept result again";

    /// <summary>Why a scan of a wall without a model is refused while <see cref="ScanUploadOptions.CreateEnabled"/> is off.</summary>
    public const string NoModelRefusal = "The wall has no 3D model yet; scans can only update walls that have one.";

    /// <summary>Why nothing else starts on a wall while a scan's proposed 3D model waits.</summary>
    public const string ProposalWaitsRefusal = "A scan's proposed 3D model of this wall waits for confirmation; confirm or discard it first.";

    private const string Action = "Processing an iPhone scan";

    public async Task<bool> MayProcessAsync(Guid wallId, CancellationToken ct)
    {
        try
        {
            await using var db = await OpenForAdminAsync(wallId, ct);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            return false;
        }
    }

    public async Task<ScanProcessInfo> GetInfoAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        var (capture, manifest) = await LoadAsync(db, wallId, scanId, ct);
        var hasModel = await db.WallGeometryModels.AnyAsync(m => m.WallId == wallId && m.IsActive, ct);
        var openUpdate = await HasOpenUpdateAsync(db, wallId, ct);
        var job = await LatestJobAsync(db, scanId, ct);
        var confirmBlocked = await ConfirmBlockedAsync(db, wallId, ct);
        return new ScanProcessInfo(
            scanId, ScanJobPhotos.Offered(manifest), hasModel, openUpdate, await BlockedAsync(db, capture, hasModel, ct), job?.Id,
            job is { Status: GpuJobStatus.Claimed or GpuJobStatus.Running } ? null : await queue.ScanRunnerAvailabilityAsync(db, wallId, !hasModel, ct),
            hasModel && confirmBlocked is not null ? ScanResultImporter.ImportNeedsWallAdmin : confirmBlocked);
    }

    public async Task<ScanRunnerAvailability> RunnerAvailabilityAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = await OpenForAdminAsync(wallId, ct);
        var hasModel = await db.WallGeometryModels.AnyAsync(m => m.WallId == wallId && m.IsActive, ct);
        return await queue.ScanRunnerAvailabilityAsync(db, wallId, !hasModel, ct);
    }

    /// <summary>
    /// Why processing of <paramref name="capture"/> cannot start, or null: it is not received, failed, or imported with its
    /// update discarded (<see cref="ImportedBlockAsync"/>), the wall has no active model (unless
    /// <see cref="ScanUploadOptions.CreateEnabled"/> lets its scan run as a create job), another update of the wall is open,
    /// another scan of the wall is on its way to one (only one update can be open), or a failed scan would go back over the
    /// wall's waiting scans.
    /// </summary>
    internal async Task<string?> BlockedAsync(BlocwerkDbContext db, WallCapture capture, bool hasModel, CancellationToken ct)
    {
        if (capture.Status == WallCaptureStatus.ModelProposed)
        {
            return ProposalWaitsRefusal;
        }

        if (capture.Status == WallCaptureStatus.Imported)
        {
            if (await ImportedBlockAsync(db, capture, ct) is { } imported)
            {
                return imported;
            }
        }
        else if (!ScanStates.MayStart(capture.Status))
        {
            return ScanStates.IsBusy(capture.Status) ? "This scan is being processed." : "This scan cannot be processed now.";
        }

        // Without its raw files only a kept result can still be imported; a new run has nothing to read.
        if (RawGone(files, capture.Id) && await LatestJobAsync(db, capture.Id, ct) is not { Status: GpuJobStatus.Succeeded, ResultPath: not null })
        {
            return RawGoneRefusal;
        }

        if (!hasModel && !(uploadOptions?.CreateEnabled ?? false))
        {
            return NoModelRefusal;
        }

        if (await HasOpenUpdateAsync(db, capture.WallId, ct))
        {
            return "Another update of this wall is open. Finish or discard it first.";
        }

        var others = db.WallCaptures.AsNoTracking().Where(c => c.WallId == capture.WallId && c.Id != capture.Id
                                                               && c.GeometryMode == WallCaptureGeometryMode.Device);
        if (await others.AnyAsync(c => c.Status >= WallCaptureStatus.ProcessingQueued && c.Status <= WallCaptureStatus.Importing, ct))
        {
            return "Another scan of this wall is being processed. Wait until its update is open.";
        }

        if (await others.AnyAsync(c => c.Status == WallCaptureStatus.ModelProposed, ct))
        {
            return ProposalWaitsRefusal;
        }

        var max = (uploadOptions ?? new ScanUploadOptions()).MaxWaitingScansPerWall;
        return capture.Status is WallCaptureStatus.ProcessingFailed or WallCaptureStatus.Imported
               && await others.CountAsync(c => c.Status >= WallCaptureStatus.Received && c.Status <= WallCaptureStatus.Importing, ct) >= max
            ? $"This wall already has {max} scans waiting; process or remove one of them first."
            : null;
    }

    /// <summary>Whether an update of the wall is open (a run not yet applied, or a staged update session).</summary>
    internal static async Task<bool> HasOpenUpdateAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        await db.WallRefreshes.AnyAsync(r => r.WallId == wallId && r.Status <= WallRefreshStatus.Applying, ct)
        || await WallUpdateSessions.FindOpenAsync(db, wallId, ct) is not null;

    /// <summary>The scan's newest processing job, or null.</summary>
    internal static Task<GpuJob?> LatestJobAsync(BlocwerkDbContext db, Guid scanId, CancellationToken ct) =>
        db.GpuJobs.AsNoTracking().Where(j => j.CaptureId == scanId && j.Kind == GpuJobKind.ProcessScan)
            .OrderByDescending(j => j.CreatedAt).FirstOrDefaultAsync(ct);

    /// <summary>
    /// A context for a caller who may process scans of <paramref name="wallId"/>: its owner or an admin of it, or an
    /// administrator of the installation; never a kiosk or a visitor.
    /// </summary>
    private async Task<BlocwerkDbContext> OpenForAdminAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync(ct);
        try
        {
            db.CurrentUserId = user.Id;
            KioskGuard.EnsureNotKiosk(kioskContext, db, Action);
            WallAdminGuard.EnsureNotForeignWall(db, wallId);
            if (KioskViewing.IsVisitor(kioskContext)
                || !(await WallAdminGuard.IsWallAdminAsync(db, wallId, user.Id, ct) || await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct)))
            {
                throw new UnauthorizedAccessException($"User {user.Id} may not process scans of wall {wallId}.");
            }

            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    /// <summary>The scan's capture and manifest; 404 when the id is no received scan of this wall.</summary>
    private static async Task<(WallCapture Capture, ScanManifest Manifest)> LoadAsync(
        BlocwerkDbContext db, Guid wallId, Guid scanId, CancellationToken ct)
    {
        var capture = await db.WallCaptures.FirstOrDefaultAsync(
                          c => c.Id == scanId && c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device, ct);
        if (capture is null || !ScanStates.IsReceived(capture.Status))
        {
            throw new ScanUploadException(ScanUploadException.NotFound, "There is no received scan with this id on this wall.");
        }

        var json = await db.WallScans.Where(s => s.CaptureId == scanId).Select(s => s.ManifestJson).FirstAsync(ct);
        return (capture, JsonSerializer.Deserialize<ScanManifest>(json, CapturePackageFiles.Json)!);
    }
}
