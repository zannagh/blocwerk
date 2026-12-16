// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>
/// The pick of the deployment runner (<see cref="RunnerScope.Deployment"/>): it serves every wall that did not opt out
/// (<see cref="Wall.DeploymentRunnerOptOut"/>), and always last. A scan goes to it only as the installation's fallback
/// (<see cref="ScanRunnerRule"/>); any other job only while no runner of the wall's own or approved shared ones that could
/// take it is online, not paused and idle. One of those that failed the job does not hold it back.
/// </summary>
public sealed partial class GpuJobQueue
{
    private async Task<GpuJob?> PickForDeploymentAsync(
        BlocwerkDbContext db, GpuRunner runner, IQueryable<GpuJob> queued, IReadOnlyCollection<Guid> served, long? maxBundleBytes, CancellationToken ct)
    {
        if (await PickScanFallbackAsync(db, runner, served, maxBundleBytes, ct) is { } scan)
        {
            return scan;
        }

        var walls = DeploymentServedWalls(db);
        var candidates = await queued.Where(j => j.Kind != GpuJobKind.ProcessScan && walls.Contains(j.WallId))
            .OrderBy(j => j.CreatedAt).Take(CandidateWindow).ToListAsync(ct);
        if (candidates.Count == 0)
        {
            return null;
        }

        var preferred = await PreferredTakeAsync(db, candidates, ct);
        var eligible = candidates.Where(j => Rank(false, true, true, preferred.Contains(j.Id)) is not null).ToList();
        return await FirstNotLeftToOthersAsync(db, runner.Id, eligible, ct);
    }

    /// <summary>
    /// The candidates an own or approved shared runner of their wall would be given now, by the same rules as its own pick:
    /// it is online, not paused and idle, able (kind, quality, memory), within the bundle size it downloads and did not fail
    /// the job; and a shared runner only where no own runner of the wall that could train the job is online (busy or not).
    /// </summary>
    private async Task<HashSet<Guid>> PreferredTakeAsync(BlocwerkDbContext db, List<GpuJob> candidates, CancellationToken ct)
    {
        var walls = candidates.Select(j => j.WallId).Distinct().ToList();
        var online = Now - options.OnlineWindow;
        var own = await Assignments(db).Where(rw => walls.Contains(rw.WallId) && rw.Runner.LastSeenAt >= online && rw.Runner.Paused != true)
            .Select(rw => new ServingRunner { WallId = rw.WallId, Runner = rw.Runner }).AsNoTracking().ToListAsync(ct);
        var shared = await Approvals(db).Where(a => walls.Contains(a.WallId) && a.Runner.LastSeenAt >= online && a.Runner.Paused != true)
            .Select(a => new ServingRunner { WallId = a.WallId, Runner = a.Runner }).AsNoTracking().ToListAsync(ct);
        var ids = own.Concat(shared).Select(s => s.Runner.Id).ToList();
        var busy = (await db.GpuJobs.Where(j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && ids.Contains(j.ClaimedByRunnerId!.Value))
            .Select(j => j.ClaimedByRunnerId!.Value).ToListAsync(ct)).ToHashSet();

        // A runner holds one job at a time, a recognition job included (RunnerClaimDispatcher).
        busy.UnionWith(await db.RecognitionJobs
            .Where(j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && ids.Contains(j.ClaimedByRunnerId!.Value))
            .Select(j => j.ClaimedByRunnerId!.Value).ToListAsync(ct));

        bool Trains(GpuJob job, ServingRunner s) =>
            s.WallId == job.WallId && !GpuJobFailedRunners.Contains(job, s.Runner.Id)
            && Able(job, s.Runner.MaxQuality, s.Runner.Capabilities, s.Runner.TexturesMemoryMb, s.Runner.MemoryBudgetMb);
        bool TakesNow(GpuJob job, ServingRunner s) =>
            Trains(job, s) && !busy.Contains(s.Runner.Id) && !(bundleLimits.TryGetValue(s.Runner.Id, out var limit) && job.BundleBytes > limit);

        return candidates.Where(j => own.Any(o => TakesNow(j, o)) || (!own.Any(o => Trains(j, o)) && shared.Any(r => TakesNow(j, r))))
            .Select(j => j.Id).ToHashSet();
    }
}
