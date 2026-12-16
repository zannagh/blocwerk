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

        var preferred = await PreferredRunnersIdleAsync(db, candidates.Select(j => j.WallId).Distinct().ToList(), ct);
        var eligible = candidates.Where(j => Rank(
            false, true, true,
            preferred.Any(o => o.WallId == j.WallId && Able(j, o.Runner.MaxQuality, o.Runner.Capabilities, o.Runner.TexturesMemoryMb, o.Runner.MemoryBudgetMb)
                               && !GpuJobFailedRunners.Contains(j, o.Runner.Id))) is not null).ToList();
        return await FirstNotLeftToOthersAsync(db, runner.Id, eligible, ct);
    }

    /// <summary>The walls' own and approved shared runners (not the deployment runner) that are online, not paused and idle.</summary>
    private async Task<List<ServingRunner>> PreferredRunnersIdleAsync(BlocwerkDbContext db, List<Guid> walls, CancellationToken ct)
    {
        var online = Now - options.OnlineWindow;
        var busy = db.GpuJobs.Where(j => j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running);
        return await ServingRunners(db)
            .Where(s => walls.Contains(s.WallId) && s.Runner.Scope != RunnerScope.Deployment && s.Runner.LastSeenAt >= online
                        && s.Runner.Paused != true && !busy.Any(j => j.ClaimedByRunnerId == s.Runner.Id))
            .AsNoTracking().ToListAsync(ct);
    }
}
