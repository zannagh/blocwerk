// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>The deployment runner's state for the runner pages (<see cref="DeploymentRunnerState"/>).</summary>
public sealed partial class GpuJobQueue
{
    /// <summary>The active deployment runner's state, or null when the deployment has none (off, revoked or never set up).</summary>
    public async Task<DeploymentRunnerState?> DeploymentRunnerStateAsync(CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var online = Now - options.OnlineWindow;
        return await ActiveRunners(db).AsNoTracking().Where(r => r.Scope == RunnerScope.Deployment)
            .Select(r => new DeploymentRunnerState(
                r.Name,
                r.LastSeenAt >= online,
                r.Paused == true,
                db.GpuJobs.Any(j => j.ClaimedByRunnerId == r.Id && (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running))
                || db.RecognitionJobs.Any(j => j.ClaimedByRunnerId == r.Id && (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running)),
                r.LastSeenAt))
            .FirstOrDefaultAsync(ct);
    }
}
