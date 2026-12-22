// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Scan.Progress;

/// <inheritdoc cref="IScanProgressService"/>
public sealed class ScanProgressService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IJobProgressReader jobs,
    IKioskContext? kioskContext = null,
    TimeProvider? clock = null) : IScanProgressService
{
    /// <summary>How long a wall that already has content shows its admins a scan that failed.</summary>
    public static readonly TimeSpan FailedShown = TimeSpan.FromDays(7);

    /// <inheritdoc/>
    public async Task<ScanProgress?> GetAsync(Guid wallId, CancellationToken ct)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        if (user.Id == Guid.Empty || KioskViewing.IsVisitor(kioskContext) || !await db.Walls.AnyAsync(w => w.Id == wallId, ct)
            || await db.WallMembers.AnyAsync(m => m.WallId == wallId && m.UserId == user.Id && m.Role == WallRole.Guest, ct))
        {
            return null;
        }

        var scan = await db.WallCaptures.AsNoTracking()
            .Where(c => c.WallId == wallId && c.GeometryMode == WallCaptureGeometryMode.Device && c.Status != WallCaptureStatus.Draft)
            .OrderByDescending(c => c.Status == WallCaptureStatus.ModelProposed) // It blocks the wall's other scans.
            .ThenByDescending(c => c.CreatedAt)
            .Select(c => new { c.Id, c.Status, c.Error, c.UpdatedAt, c.CreatedAt })
            .FirstOrDefaultAsync(ct);
        var (step, reason) = scan is null ? (null, null) : await StepAsync(db, wallId, scan.Status, scan.Error, ct);
        if (scan is null || step is not { } at)
        {
            return null;
        }

        var admin = kioskContext?.IsKiosk != true && await WallAdminGuard.IsWallAdminAsync(db, wallId, user.Id, ct);
        var first = await WallFirstSetup.IsFirstSetupAsync(db, wallId);
        var old = at == ScanProgressStep.Failed && (clock ?? TimeProvider.System).GetUtcNow() - (scan.UpdatedAt ?? scan.CreatedAt) > FailedShown;
        if (!first && (!admin || old))
        {
            return null;
        }

        // An update's own failure is retried on the update's page, not by starting the scan again.
        var canStart = admin && ScanStates.MayStart(scan.Status);
        return new ScanProgress(
            scan.Id, at, first, at == ScanProgressStep.Processing ? await SecondsLeftAsync(wallId, scan.Id, ct) : null, admin ? reason : null, canStart);
    }

    private static async Task<(ScanProgressStep? Step, string? Reason)> StepAsync(
        BlocwerkDbContext db, Guid wallId, WallCaptureStatus status, string? error, CancellationToken ct) => status switch
    {
        WallCaptureStatus.Received => (ScanProgressStep.Received, null),
        WallCaptureStatus.ProcessingQueued => (ScanProgressStep.Queued, null),
        WallCaptureStatus.Processing => (ScanProgressStep.Processing, null),
        WallCaptureStatus.ModelProposed => (ScanProgressStep.ModelWaits, null),
        WallCaptureStatus.Importing => (ScanProgressStep.Importing, null),
        WallCaptureStatus.ProcessingFailed => (ScanProgressStep.Failed, error),
        WallCaptureStatus.Imported => await UpdateStepAsync(db, wallId, ct),
        _ => (null, null),
    };

    /// <summary>An imported scan goes on as a wall update: it matches the photos, then waits for an admin to apply it.</summary>
    private static async Task<(ScanProgressStep? Step, string? Reason)> UpdateStepAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var run = await db.WallRefreshes.AsNoTracking()
            .Where(r => r.WallId == wallId && db.WallUpdateSessions.Any(s =>
                s.Id == r.UpdateSessionId && s.ScanModelId != null && s.Status == WallUpdateSessionStatus.Open))
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new { r.Status, r.Error })
            .FirstOrDefaultAsync(ct);
        return run?.Status switch
        {
            WallRefreshStatus.Running or WallRefreshStatus.Applying => (ScanProgressStep.Importing, null),
            WallRefreshStatus.ReadyToApply => (ScanProgressStep.ReviewWaits, null),
            WallRefreshStatus.Failed => (ScanProgressStep.Failed, run.Error),
            _ => (null, null),
        };
    }

    private async Task<double?> SecondsLeftAsync(Guid wallId, Guid scanId, CancellationToken ct)
    {
        var running = await jobs.ReadAsync(new JobProgressScope(new HashSet<Guid> { wallId }, TimeSpan.Zero), ct);
        return running.Jobs.FirstOrDefault(j => j.Kind == JobKinds.GpuScan && j.CaptureId == scanId && j.State == JobStates.Running)?.EtaSeconds;
    }
}
