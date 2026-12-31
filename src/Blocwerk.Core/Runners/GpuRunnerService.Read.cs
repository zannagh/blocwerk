// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>The read side: the wall panel's list, the wall's jobs, the site-admin list.</summary>
public sealed partial class GpuRunnerService
{
    public async Task<IReadOnlyList<GpuRunnerInfo>> ListForWallAsync(Guid wallId)
    {
        var (db, userId) = await OpenForWallAdminAsync(wallId);
        await using (db)
        {
            var gym = db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.GymId);
            var runners = db.GpuRunners.Where(r => r.RevokedAt == null && r.Scope == RunnerScope.Owned
                && (r.SharedWithOtherWalls || r.OwnerUserId == userId || db.GpuRunnerWalls.Any(rw => rw.RunnerId == r.Id && rw.WallId == wallId)
                    || db.GpuRunnerGyms.Any(g => g.RunnerId == r.Id && gym.Contains(g.GymId))));
            return await ProjectAsync(db, runners, userId, wallId);
        }
    }

    public async Task<IReadOnlyList<GpuJobInfo>> ListJobsForWallAsync(Guid wallId)
    {
        var (db, _) = await OpenForWallAdminAsync(wallId);
        await using (db)
        {
            var jobs = await db.GpuJobs.AsNoTracking()
                .Where(j => j.WallId == wallId
                            && (j.Status == GpuJobStatus.Queued || j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running
                                || (j.Status == GpuJobStatus.Succeeded && j.InstalledAt == null)))
                .OrderBy(j => j.CreatedAt)
                .Select(j => new { Job = j, Runner = j.ClaimedByRunner == null ? null : j.ClaimedByRunner.Name })
                .ToListAsync();
            return jobs.Select(x => new GpuJobInfo(
                x.Job.Id, x.Job.CaptureId, CaptureSplatDocuments.QualityName(x.Job.Quality), x.Job.Status.ToString(),
                x.Job.Progress, x.Job.Stage, x.Job.Attempts, x.Job.CreatedAt, x.Runner, RunnerCapabilities.KindName(x.Job.Kind))).ToList();
        }
    }

    public async Task<IReadOnlyList<GpuRunnerInfo>> ListAllAsync()
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        KioskGuard.EnsureNotKiosk(kioskContext, db, AdminAction);
        await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, CancellationToken.None);
        return await ProjectAsync(db, db.GpuRunners.Where(r => r.Scope == RunnerScope.Owned && r.RemovedAt == null), user.Id, null);
    }

    private async Task<List<GpuRunnerInfo>> ProjectAsync(BlocwerkDbContext db, IQueryable<GpuRunner> runners, Guid userId, Guid? wallId)
    {
        // Authorized already; the wall names of a runner's current job must not vanish behind the membership filter.
        db.CurrentUserId = Guid.Empty;
        var rows = await runners.AsNoTracking()
            .Select(r => new
            {
                Runner = r,
                r.Owner!.CustomDisplayName,
                r.Owner.DisplayName,
                Walls = db.GpuRunnerWalls.Where(rw => rw.RunnerId == r.Id).Select(rw => rw.WallId).ToList(),
                Approved = wallId != null && db.GpuRunnerApprovals.Any(a => a.RunnerId == r.Id && a.WallId == wallId),
            })
            .ToListAsync();
        var ids = rows.Select(r => r.Runner.Id).ToList();
        var jobs = await db.GpuJobs.AsNoTracking()
            .Where(j => j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value)
                        && (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running))
            .Select(j => new { j.Id, j.ClaimedByRunnerId, j.WallId, WallName = j.Wall.Name, j.Progress, j.Stage, j.Status, j.ClaimedAt })
            .ToListAsync();

        // Should a runner hold several (a race), the running one, then the newest claim (the overview's rule).
        jobs = jobs.OrderByDescending(j => j.Status == GpuJobStatus.Running).ThenByDescending(j => j.ClaimedAt).ThenBy(j => j.Id).ToList();
        // Serving counts through the gym too.
        var served = await queue.Assignments(db).Where(a => ids.Contains(a.RunnerId))
            .Select(a => new { a.RunnerId, a.WallId }).ToListAsync();
        var online = DateTimeOffset.UtcNow - queue.Options.OnlineWindow;
        return rows.OrderBy(r => r.Runner.RevokedAt != null).ThenBy(r => r.Runner.CreatedAt).Select(r =>
        {
            var x = r.Runner;
            var job = jobs.FirstOrDefault(j => j.ClaimedByRunnerId == x.Id);

            // Another wall's job on a shared runner: the viewer only learns that the runner is busy.
            var sameWall = wallId is null || job?.WallId == wallId || job is null || x.OwnerUserId == userId;
            var current = job is null ? null
                : sameWall ? new GpuRunnerCurrentJob(job.Id, job.WallId, job.WallName, job.Progress, job.Stage)
                : GpuRunnerCurrentJob.Busy;
            return new GpuRunnerInfo(
                x.Id, x.Name, x.OwnerUserId.GetValueOrDefault(), GpuRunnerOverviewService.OwnerName(r.CustomDisplayName, r.DisplayName), x.OwnerUserId == userId,
                x.SharedWithOtherWalls, wallId is { } w && (r.Walls.Contains(w) || served.Any(s => s.RunnerId == x.Id && s.WallId == w)), x.RevokedAt is null && x.LastSeenAt >= online,
                x.RevokedAt is not null, x.KeyPrefix, x.CreatedAt, x.LastSeenAt, x.LastJobAt,
                new GpuRunnerCapabilities(x.GpuName, x.VramMb, x.MaxQuality, x.MemoryBudgetMb, x.RunnerVersion, x.Platform, x.Capabilities, x.TexturesMemoryMb),
                current,
                r.Walls.Union(served.Where(s => s.RunnerId == x.Id).Select(s => s.WallId)).Count(),
                r.Approved,
                x.RevokedAt is null && x.LastSeenAt >= online && x.Paused is true);
        }).ToList();
    }
}
