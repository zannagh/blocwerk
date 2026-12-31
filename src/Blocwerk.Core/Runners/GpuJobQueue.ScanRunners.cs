// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// The runners of scan jobs (<see cref="ScanRunnerRule"/>): the facts the rule needs, read from the database, the fallback
/// pick, and the waiting line of a queued scan job (with the no-runner notice, and the wake of the scan computer).
/// </summary>
public sealed partial class GpuJobQueue
{
    /// <summary>How long a scan job waits with no runner that may take it before the scan's uploader is told.</summary>
    internal static readonly TimeSpan ScanRunnerWaitNotice = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The installation's scan fallback: active owned runners a site admin shared whose owner is a site admin, and the
    /// deployment runner (which still stays away from a wall that opted out: <see cref="ScanFallbackRunners"/>).
    /// </summary>
    internal IQueryable<GpuRunner> InstallationRunners(BlocwerkDbContext db) =>
        ActiveRunners(db).Where(r => r.Scope == RunnerScope.Deployment
                                     || (r.Scope == RunnerScope.Owned && r.SharedWithOtherWalls
                                         && db.Users.IgnoreQueryFilters()
                                             .Any(u => u.Id == r.OwnerUserId && u.DeletedAt == null && u.Role == IdentityRole.Admin)));

    /// <summary>The installation runners that are a fallback for <paramref name="wallId"/>'s scans (honours the wall's opt-out).</summary>
    internal IQueryable<GpuRunner> ScanFallbackRunners(BlocwerkDbContext db, Guid wallId)
    {
        var served = DeploymentServedWalls(db);
        return InstallationRunners(db).Where(r => (r.Scope != RunnerScope.Deployment || served.Contains(wallId))
                                          && !OwnRunnersOnlyWalls.In(db).Contains(wallId));
    }

    /// <summary>The runner's role for <paramref name="wallId"/>'s scans.</summary>
    internal async Task<ScanRunnerRole> ScanRoleAsync(BlocwerkDbContext db, Guid runnerId, Guid wallId, CancellationToken ct)
    {
        var facts = await ActiveRunners(db).Where(r => r.Id == runnerId && (r.Scope == RunnerScope.Owned || r.Scope == RunnerScope.Deployment))
            .Select(r => new
            {
                r.Scope,
                r.SharedWithOtherWalls,
                OwnerIsSiteAdmin = db.Users.IgnoreQueryFilters().Any(u => u.Id == r.OwnerUserId && u.DeletedAt == null && u.Role == IdentityRole.Admin),
            })
            .FirstOrDefaultAsync(ct);
        if (facts?.Scope == RunnerScope.Deployment)
        {
            return await ScanFallbackRunners(db, wallId).AnyAsync(r => r.Id == runnerId, ct) ? ScanRunnerRole.Fallback : ScanRunnerRole.None;
        }

        if (facts is null)
        {
            return ScanRunnerRole.None;
        }

        var role = ScanRunnerRule.RoleOf(
            await Assignments(db).AnyAsync(rw => rw.RunnerId == runnerId && rw.WallId == wallId, ct), facts.SharedWithOtherWalls, facts.OwnerIsSiteAdmin);

        // A fallback is somebody else's runner: none for a wall that only uses its own.
        return role == ScanRunnerRole.Fallback && await OwnRunnersOnlyWalls.AppliesAsync(db, wallId, ct) ? ScanRunnerRole.None : role;
    }

    /// <summary>
    /// Whether an own runner of the job's wall (but <paramref name="exceptRunnerId"/>) that processes scans is online, not
    /// paused and idle, and did not fail this job: one that failed it leaves it to the installation's runner
    /// (<see cref="FirstNotLeftToOthersAsync"/>), so it must not hold that runner back in turn.
    /// </summary>
    internal async Task<bool> OwnScanRunnerAvailableAsync(BlocwerkDbContext db, GpuJob job, Guid? exceptRunnerId, CancellationToken ct)
    {
        var online = Now - options.OnlineWindow;
        var failed = GpuJobFailedRunners.Parse(job.FailedRunnerIdsJson);
        var busy = db.GpuJobs.Where(j => j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running);

        // A runner holds one job at a time, a recognition job included (RunnerClaimDispatcher).
        var recognizing = db.RecognitionJobs.Where(j => j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running);
        var capabilities = await Assignments(db)
            .Where(rw => rw.WallId == job.WallId && rw.RunnerId != exceptRunnerId && !failed.Contains(rw.RunnerId)
                         && rw.Runner.LastSeenAt >= online && rw.Runner.Paused != true && !busy.Any(j => j.ClaimedByRunnerId == rw.RunnerId)
                         && !recognizing.Any(j => j.ClaimedByRunnerId == rw.RunnerId))
            .Select(rw => rw.Runner.Capabilities).ToListAsync(ct);
        return capabilities.Any(c => RunnerCapabilities.AllowsJob(c, job));
    }

    /// <summary>
    /// For an installation runner: the oldest queued scan job of a wall it does not serve whose own runners cannot take it
    /// now, within the runner's bundle size and not one it failed while another runner may take it; null for any other
    /// runner or when there is none.
    /// </summary>
    private async Task<GpuJob?> PickScanFallbackAsync(
        BlocwerkDbContext db, GpuRunner runner, IReadOnlyCollection<Guid> served, long? maxBundleBytes, CancellationToken ct)
    {
        if (!RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.ProcessScan) || !await InstallationRunners(db).AnyAsync(r => r.Id == runner.Id, ct))
        {
            return null;
        }

        var creates = RunnerCapabilities.Has(runner.Capabilities, RunnerCapabilities.ProcessScanCreate);
        var anyWall = runner.Scope != RunnerScope.Deployment;
        var fallbackFor = DeploymentServedWalls(db);
        var jobs = await db.GpuJobs.AsNoTracking()
            .Where(j => j.Status == GpuJobStatus.Queued && j.Kind == GpuJobKind.ProcessScan && !served.Contains(j.WallId)
                        && (anyWall || fallbackFor.Contains(j.WallId)) && !OwnRunnersOnlyWalls.In(db).Contains(j.WallId)
                        && (creates || j.GeometryModelId != Guid.Empty) && (maxBundleBytes == null || j.BundleBytes <= maxBundleBytes))
            .OrderBy(j => j.SortAt).Take(CandidateWindow).ToListAsync(ct);
        var mayTake = new List<GpuJob>();
        foreach (var job in jobs)
        {
            if (ScanRunnerRule.MayClaim(ScanRunnerRole.Fallback, await OwnScanRunnerAvailableAsync(db, job, runner.Id, ct)))
            {
                mayTake.Add(job);
            }
        }

        // As any pick: a job this runner failed is left to another idle runner that may take it, for a while.
        return await FirstNotLeftToOthersAsync(db, runner.Id, mayTake, ct);
    }

    /// <summary>
    /// The waiting line of a queued scan job, counting only the runners that may take it (the wall's own and the
    /// installation's that process scans, and for a create job those that also make a wall's first model). With none
    /// online the scan's uploader is told once after <see cref="ScanRunnerWaitNotice"/>, unless the scan computer is woken
    /// for it (<see cref="WakeStageAsync"/>).
    /// </summary>
    private async Task<string> ScanWaitingStageAsync(BlocwerkDbContext db, GpuJob job, CancellationToken ct)
    {
        var online = Now - options.OnlineWindow;
        var facts = await ScanRunnerFactsAsync(db, job.WallId, ct);
        var runners = facts.Where(r => r.LastSeenAt >= online).ToList();
        var able = runners.Where(r => RunnerCapabilities.AllowsJob(r.Capabilities, job)).ToList();
        var ids = able.Where(r => !r.Paused).Select(r => r.Id).ToList();
        var busy = await db.GpuJobs.CountAsync(
            j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value), ct);

        // The same words as the start dialog and the API; with a runner online the line counts them as for any job.
        var availability = ScanRunnerAvailability.Evaluate(facts, RunnerCapabilities.IsScanCreate(job), online);
        var stage = availability.Message
                    ?? WaitingStage(job.Quality, ids.Count, busy, able.Count(r => r.Paused), GpuJobKind.ProcessScan);
        if (ids.Count == 0)
        {
            logger.LogInformation("Scan job {JobId} of wall {WallId} waits: no runner that may process it is online", job.Id, job.WallId);
        }
        else if (Now - job.CreatedAt >= ScanRunnerWaitNotice)
        {
            // Runners are online, yet none took it: an own runner that looks idle but does not claim also keeps the
            // installation's fallback away (ScanRunnerRule), so this is told too.
            logger.LogWarning(
                "Scan job {JobId} of wall {WallId} still waits after {Minutes} minutes with {Online} runners online ({Busy} busy): one may be stuck",
                job.Id, job.WallId, (int)(Now - job.CreatedAt).TotalMinutes, ids.Count, busy);
        }

        var forWake = ScanRunnerAvailability.Evaluate(
            await ForWakeAsync(db, facts, c => RunnerCapabilities.AllowsJob(c, job), ct),
            RunnerCapabilities.IsScanCreate(job),
            online);
        if (forWake.Reason == ScanRunnerNoneReason.NoRunner && await WakeStageAsync(db, job, ct) is { } waking)
        {
            // Waking decides what the uploader is told: a push only when the scan computer did not start.
            return waking;
        }

        if (Now - job.CreatedAt >= ScanRunnerWaitNotice)
        {
            await NotifyNoRunnerOnceAsync(db, job, ids.Count > 0, false, ct);
        }

        return stage;
    }
}
