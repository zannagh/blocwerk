// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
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
    IKioskContext? kioskContext = null) : IWallScanProcessService
{
    /// <summary>The scan's stage while its job waits.</summary>
    public const string QueuedStage = "Waiting for the wall's 3D runner to process it";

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
        return new ScanProcessInfo(
            scanId, ScanJobPhotos.Offered(manifest), hasModel, openUpdate, Blocked(capture.Status, hasModel, openUpdate), job?.Id);
    }

    /// <summary>Why processing cannot start, or null.</summary>
    internal static string? Blocked(WallCaptureStatus status, bool hasModel, bool openUpdate) =>
        !ScanStates.MayStart(status) ? (ScanStates.IsBusy(status) ? "This scan is being processed." : "This scan cannot be processed now.")
        : !hasModel ? "The wall has no 3D model yet; scans can only update walls that have one."
        : openUpdate ? "Another update of this wall is open. Finish or discard it first."
        : null;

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
