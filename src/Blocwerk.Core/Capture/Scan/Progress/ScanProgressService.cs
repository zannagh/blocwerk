// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Progress;

/// <inheritdoc cref="IScanProgressService"/>
public sealed class ScanProgressService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IJobProgressReader jobs,
    ICaptureFileStore files,
    IKioskContext? kioskContext = null,
    TimeProvider? clock = null) : IScanProgressService
{
    /// <summary>How long a wall that already has content shows its admins a scan that failed or whose 3D model was dropped.</summary>
    public static readonly TimeSpan FailedShown = TimeSpan.FromDays(7);

    /// <inheritdoc/>
    public async Task<ScanProgress?> GetAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        if (user.Id == Guid.Empty || KioskViewing.IsVisitor(kioskContext) || !await db.Walls.AnyAsync(w => w.Id == wallId, ct))
        {
            return null;
        }

        if (await db.WallMembers.AnyAsync(m => m.WallId == wallId && m.UserId == user.Id && m.Role == WallRole.Guest, ct)
            && await GymWallAccess.RoleAsync(db, wallId, user.Id, ct) is null)
        {
            return null;
        }

        var admin = kioskContext?.IsKiosk != true && await WallAdminGuard.IsWallAdminAsync(db, wallId, user.Id, ct);
        var first = await WallFirstSetup.IsFirstSetupAsync(db, wallId);
        if (!first && !admin)
        {
            return null;
        }

        var scan = await db.WallCaptures.AsNoTracking()
            .Where(c => c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device && c.Status != WallCaptureStatus.Draft)
            .OrderByDescending(c => c.Status == WallCaptureStatus.ModelProposed) // It blocks the wall's other scans.
            .ThenByDescending(c => c.CreatedAt)
            .Select(c => new { c.Id, c.Status, c.Error, c.UpdatedAt, c.CreatedAt })
            .FirstOrDefaultAsync(ct);
        var (step, reason) = scan is null ? (null, null) : await StepAsync(db, scan.Id, scan.Status, scan.Error, ct);
        if (scan is null || step is not { } at)
        {
            return null;
        }

        var old = at is ScanProgressStep.Failed or ScanProgressStep.UpdateFailed or ScanProgressStep.ModelDropped
                  && (clock ?? TimeProvider.System).GetUtcNow() - (scan.UpdatedAt ?? scan.CreatedAt) > FailedShown;
        var discarded = at is ScanProgressStep.NotChecked or ScanProgressStep.UpdateDiscarded or ScanProgressStep.StartedAgain;
        if (!first && (old || discarded))
        {
            return null;
        }

        // A scan whose update came to nothing is imported again from its kept result.
        var mayStart = admin && (ScanStates.MayStart(scan.Status) || discarded || at == ScanProgressStep.UpdateFailed);
        var scanAgain = mayStart && at == ScanProgressStep.Failed && RunnerFailureWords.NeedsAnotherScan(reason);

        // Files are read only for a viewer who may start; the reason then takes the place of one that says to retry.
        if (mayStart && !scanAgain && await WallScanProcessService.RefusedForRawFilesAsync(db, files, wallId, scan.Id, scan.Status, ct))
        {
            (scanAgain, reason) = (true, WallScanProcessService.RawGoneRefusal);
        }

        return new ScanProgress(
            scan.Id, at, first, at == ScanProgressStep.Processing ? await SecondsLeftAsync(wallId, scan.Id, ct) : null, admin ? reason : null,
            mayStart && !scanAgain, scanAgain);
    }

    /// <inheritdoc/>
    public async Task<int> GenerationAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return await db.Walls.Where(w => w.Id == wallId).Select(w => w.CurrentGeneration).FirstOrDefaultAsync(ct);
    }

    private async Task<(ScanProgressStep? Step, string? Reason)> StepAsync(
        BlocwerkDbContext db, Guid scanId, WallCaptureStatus status, string? error, CancellationToken ct) => status switch
    {
        WallCaptureStatus.Received => (ScanProgressStep.Received, null),
        WallCaptureStatus.ProcessingQueued => (ScanProgressStep.Queued, null),
        WallCaptureStatus.Processing => (ScanProgressStep.Processing, null),
        WallCaptureStatus.ModelProposed => (ScanProgressStep.ModelWaits, null),
        WallCaptureStatus.Importing => (ScanProgressStep.Importing, null),
        WallCaptureStatus.ProcessingFailed when error == WallScanProcessService.StartedAgainReason => (ScanProgressStep.StartedAgain, null),
        WallCaptureStatus.ProcessingFailed when error == WallScanProcessService.DiscardedReason => (ScanProgressStep.ModelDropped, null),
        WallCaptureStatus.ProcessingFailed => (ScanProgressStep.Failed, error),
        WallCaptureStatus.Imported => await UpdateStepAsync(db, scanId, ct),
        _ => (null, null),
    };

    /// <summary>
    /// An imported scan goes on as a wall update: it matches the photos, then waits for an admin to apply it. The scan's own
    /// run is read whatever became of its update session: a run that fails or is left for a day closes that session first.
    /// </summary>
    private async Task<(ScanProgressStep? Step, string? Reason)> UpdateStepAsync(BlocwerkDbContext db, Guid scanId, CancellationToken ct)
    {
        if (await WallScanProcessService.ScanRunAsync(db, files, scanId, ct) is not { } run)
        {
            return (null, null);
        }

        var session = await WallScanProcessService.SessionStatusAsync(db, run, ct);
        return run.Status switch
        {
            _ when session == WallUpdateSessionStatus.Promoted => (null, null), // Live, also when the run was not told.
            WallRefreshStatus.Running or WallRefreshStatus.Applying => (ScanProgressStep.Importing, null),
            WallRefreshStatus.ReadyToApply => (ScanProgressStep.ReviewWaits, null),
            WallRefreshStatus.Failed => (ScanProgressStep.UpdateFailed, run.Error == UserFacingException.GenericMessage ? null : run.Error),
            WallRefreshStatus.Discarded when run.Error == WallRefreshProcessor.IdleDiscard => (ScanProgressStep.NotChecked, null),
            WallRefreshStatus.Discarded => (ScanProgressStep.UpdateDiscarded, null),
            WallRefreshStatus.Done when session == WallUpdateSessionStatus.Discarded => (ScanProgressStep.UpdateDiscarded, null),
            _ => (null, null),
        };
    }

    private async Task<double?> SecondsLeftAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        var running = await jobs.ReadAsync(new JobProgressScope(new HashSet<Guid> { wallId }, TimeSpan.Zero), ct);
        return running.Jobs.FirstOrDefault(j => j.Kind == JobKinds.GpuScan && j.CaptureId == scanId && j.State == JobStates.Running)?.EtaSeconds;
    }
}
