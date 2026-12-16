// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Which queued job a claiming runner gets. Besides quality and eligibility (<see cref="Rank"/>): a job whose bundle is
/// larger than the runner downloads is not offered to it, and a job this runner already failed
/// (<see cref="GpuJobFailedRunners"/>) is left to another runner that may train it and is online and idle, so a retry
/// does not land on the very card that just ran out of memory. The job never waits on that for long: with no such
/// runner, or once <see cref="LeaveToOthersFor"/> has passed since the failed claim without one taking it (it may refuse
/// it for reasons the server does not know, such as the bundle size), the runner that failed it may try again.
/// </summary>
public sealed partial class GpuJobQueue
{
    /// <summary>How long a job a runner failed is left to other runners before that runner may take it again anyway.</summary>
    internal static readonly TimeSpan LeaveToOthersFor = TimeSpan.FromMinutes(15);

    private async Task<GpuJob?> PickAsync(
        BlocwerkDbContext db, GpuRunner runner, SplatQuality cap, long? maxBundleBytes, CancellationToken ct)
    {
        var served = await Assignments(db).Where(rw => rw.RunnerId == runner.Id).Select(rw => rw.WallId).ToListAsync(ct);
        bundleLimits[runner.Id] = maxBundleBytes;

        // A scan job's quality means nothing (one queued before runners processed scans may still say High): any cap takes it.
        var queued = db.GpuJobs.AsNoTracking()
            .Where(j => j.Status == GpuJobStatus.Queued && (j.Quality <= cap || j.Kind == GpuJobKind.ProcessScan));
        queued = OfferedKinds(queued, runner);
        if (maxBundleBytes is { } max)
        {
            queued = queued.Where(j => j.BundleBytes <= max);
        }

        var own = await queued.Where(j => served.Contains(j.WallId)).OrderBy(j => j.CreatedAt).Take(CandidateWindow).ToListAsync(ct);
        var ownPick = await FirstNotLeftToOthersAsync(db, runner.Id, own, ct);
        if (ownPick is not null || runner.Scope == RunnerScope.Deployment)
        {
            // The deployment runner serves no wall as its own: it goes last, after the walls' own and approved runners.
            return ownPick ?? await PickForDeploymentAsync(db, runner, queued, served, maxBundleBytes, ct);
        }

        if (!runner.SharedWithOtherWalls)
        {
            return null;
        }

        // A scan of another wall only as the installation's fallback (ScanRunnerRule), never through a wall's approval.
        if (await PickScanFallbackAsync(db, runner, served, maxBundleBytes, ct) is { } scan)
        {
            return scan;
        }

        // Only walls whose admin approved THIS runner are candidates at all.
        var approved = await Approvals(db).Where(a => a.RunnerId == runner.Id).Select(a => a.WallId).ToListAsync(ct);
        var candidates = await queued.Where(j => j.Kind != GpuJobKind.ProcessScan && !served.Contains(j.WallId) && approved.Contains(j.WallId))
            .OrderBy(j => j.CreatedAt).Take(CandidateWindow).ToListAsync(ct);
        if (candidates.Count == 0)
        {
            return null;
        }

        var walls = candidates.Select(j => j.WallId).Distinct().ToList();
        var online = Now - options.OnlineWindow;
        var ownOnline = await Assignments(db)
            .Where(rw => walls.Contains(rw.WallId) && rw.RunnerId != runner.Id && rw.Runner.LastSeenAt >= online && rw.Runner.Paused != true)
            .Select(rw => new { rw.WallId, rw.RunnerId, rw.Runner.MaxQuality, rw.Runner.Capabilities, rw.Runner.TexturesMemoryMb, rw.Runner.MemoryBudgetMb }).ToListAsync(ct);

        // An own runner that already failed the job does not keep a shared one from helping.
        var eligible = candidates.Where(j => Rank(
            false, true, true,
            ownOnline.Any(o => o.WallId == j.WallId && Able(j, o.MaxQuality, o.Capabilities, o.TexturesMemoryMb, o.MemoryBudgetMb)
                               && !GpuJobFailedRunners.Contains(j, o.RunnerId))) is not null).ToList();
        return await FirstNotLeftToOthersAsync(db, runner.Id, eligible, ct);
    }

    /// <summary>
    /// The first of <paramref name="jobs"/> (oldest first) for <paramref name="runnerId"/>: one it did not fail, or one it
    /// failed that no other runner online may train (then it tries again; the attempt budget still ends it).
    /// </summary>
    private async Task<GpuJob?> FirstNotLeftToOthersAsync(BlocwerkDbContext db, Guid runnerId, List<GpuJob> jobs, CancellationToken ct)
    {
        foreach (var job in jobs)
        {
            var failed = GpuJobFailedRunners.Parse(job.FailedRunnerIdsJson);
            var waitedLongEnough = Now - (job.ClaimedAt ?? job.CreatedAt) >= LeaveToOthersFor;
            if (!failed.Contains(runnerId) || waitedLongEnough || !await AnotherRunnerIdleAsync(db, job, failed, ct))
            {
                return job;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a runner that did not fail <paramref name="job"/>, may train it (<see cref="ServingRunners(BlocwerkDbContext, Guid)"/>,
    /// for a scan the wall's own and <see cref="ScanFallbackRunners"/>) at its quality, is online and holds no claim right now.
    /// </summary>
    private async Task<bool> AnotherRunnerIdleAsync(BlocwerkDbContext db, GpuJob job, IReadOnlyList<Guid> failed, CancellationToken ct)
    {
        var online = Now - options.OnlineWindow;
        var busy = db.GpuJobs.Where(j => j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running);

        // A scan is never processed through a wall's approval of a shared runner, only by the installation's (ScanRunnerRule).
        var candidates = job.Kind == GpuJobKind.ProcessScan
            ? Assignments(db).Where(rw => rw.WallId == job.WallId).Select(rw => rw.Runner).Union(ScanFallbackRunners(db, job.WallId))
            : ServingRunners(db, job.WallId);
        var idle = await candidates
            .Where(r => r.LastSeenAt >= online && r.Paused != true && !failed.Contains(r.Id) && !busy.Any(j => j.ClaimedByRunnerId == r.Id))
            .Select(r => new { r.MaxQuality, r.Capabilities, r.TexturesMemoryMb, r.MemoryBudgetMb }).ToListAsync(ct);
        return idle.Any(r => Able(job, r.MaxQuality, r.Capabilities, r.TexturesMemoryMb, r.MemoryBudgetMb));
    }

    /// <summary>
    /// The queued jobs this runner is offered: splat jobs unless it advertises only <c>textures</c>, and textures jobs only
    /// when it advertises <c>textures</c> and has the memory the job needs, hold detection jobs only when it advertises
    /// <c>detect-holds</c>, splat prepare / finish jobs only when it names <c>splat-prepare</c> / <c>splat-finish</c> and its
    /// memory budget covers the job's; scan jobs only when it names <c>process-scan</c>, and scan create jobs only when it
    /// names <c>process-scan-create</c> too. A runner without capabilities (an older version) never sees any of those.
    /// </summary>
    private static IQueryable<GpuJob> OfferedKinds(IQueryable<GpuJob> queued, GpuRunner runner)
    {
        var splat = RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.Splat);
        var textures = RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.Textures);
        var holds = RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.DetectHolds);
        var panels = RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.RegisterPanels);
        var prepare = RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.SplatPrepare);
        var finish = RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.SplatFinish);
        var scans = RunnerCapabilities.Allows(runner.Capabilities, GpuJobKind.ProcessScan);
        var creates = RunnerCapabilities.Has(runner.Capabilities, RunnerCapabilities.ProcessScanCreate);
        var memory = runner.TexturesMemoryMb ?? 0;
        var budget = runner.MemoryBudgetMb ?? 0;
        return queued.Where(j => (splat && j.Kind == GpuJobKind.Splat)
                                 || (textures && j.Kind == GpuJobKind.Textures && (j.RequiredMemoryMb ?? 0) <= memory)
                                 || (holds && j.Kind == GpuJobKind.DetectHolds)
                                 || (panels && j.Kind == GpuJobKind.RegisterPanels)
                                 || (prepare && j.Kind == GpuJobKind.SplatPrepare && (j.RequiredMemoryMb ?? 0) <= budget)
                                 || (finish && j.Kind == GpuJobKind.SplatFinish && (j.RequiredMemoryMb ?? 0) <= budget)
                                 || (scans && j.Kind == GpuJobKind.ProcessScan && (creates || j.GeometryModelId != Guid.Empty)));
    }

    /// <summary>Whether a runner with these reported facts could take <paramref name="job"/> (quality, kind, memory).</summary>
    internal static bool Able(GpuJob job, string? maxQuality, string? capabilities, int? texturesMemoryMb, int? memoryBudgetMb) =>
        RunnerCapabilities.AllowsJob(capabilities, job)
        && job.Kind switch
        {
            GpuJobKind.Textures => (job.RequiredMemoryMb ?? 0) <= (texturesMemoryMb ?? 0),
            GpuJobKind.SplatPrepare or GpuJobKind.SplatFinish => (job.RequiredMemoryMb ?? 0) <= (memoryBudgetMb ?? 0),
            GpuJobKind.ProcessScan => true,
            _ => QualityCap(maxQuality, null) >= job.Quality,
        };
}
