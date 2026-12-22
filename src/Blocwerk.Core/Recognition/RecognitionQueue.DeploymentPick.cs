// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// The place of the deployment runner (<see cref="RunnerScope.Deployment"/>) in the recognition queue: last, as for 3D jobs.
/// </summary>
public sealed partial class RecognitionQueue
{
    /// <summary>
    /// The candidates another runner could take now, which the deployment runner therefore leaves: the instance runner, or one
    /// of the wall's own or approved shared ones, is online, not paused, able (kind and memory), did not fail the job and holds
    /// no job of either queue. The instance runner counts as busy as soon as one of its processes holds a job.
    /// </summary>
    private async Task<HashSet<Guid>> TakenBeforeDeploymentAsync(BlocwerkDbContext db, List<RecognitionJob> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0)
        {
            return [];
        }

        var walls = candidates.Select(j => j.WallId).Distinct().ToList();
        var idle = IdleRunners(db);
        var instance = await idle.Where(r => r.Scope == RunnerScope.Instance).AsNoTracking().ToListAsync(ct);
        var serving = await gpuQueue.ServingRunners(db)
            .Where(s => walls.Contains(s.WallId) && s.Runner.Scope != RunnerScope.Deployment && idle.Any(r => r.Id == s.Runner.Id))
            .AsNoTracking().ToListAsync(ct);

        bool Takes(RecognitionJob job, GpuRunner runner) =>
            Able(job, runner.Capabilities, runner.MemoryBudgetMb) && !GpuJobFailedRunners.Parse(job.FailedRunnerIdsJson).Contains(runner.Id);

        return candidates
            .Where(j => instance.Any(r => Takes(j, r)) || serving.Any(s => s.WallId == j.WallId && Takes(j, s.Runner)))
            .Select(j => j.Id).ToHashSet();
    }

    /// <summary>The runners that are online, not paused and hold no job of either queue.</summary>
    private IQueryable<GpuRunner> IdleRunners(BlocwerkDbContext db)
    {
        var online = Now - gpuQueue.Options.OnlineWindow;
        var holding = db.RecognitionJobs
            .Where(j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null)
            .Select(j => j.ClaimedByRunnerId!.Value);
        var training = db.GpuJobs
            .Where(j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null)
            .Select(j => j.ClaimedByRunnerId!.Value);
        return gpuQueue.ActiveRunners(db)
            .Where(r => r.LastSeenAt >= online && r.Paused != true && !holding.Contains(r.Id) && !training.Contains(r.Id));
    }
}
