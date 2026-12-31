// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// Giving back what a runner held when it can no longer finish it (revoked, or its owner suspended): at once and without
/// using an attempt, as the 3D queue does, instead of waiting out the lease.
/// </summary>
public sealed partial class RecognitionQueue
{
    /// <summary>Requeues the recognition jobs a revoked runner held, right away and at no cost.</summary>
    public Task ReleaseRunnerAsync(Guid runnerId, CancellationToken ct) =>
        ReleaseHeldAsync(j => j.ClaimedByRunnerId == runnerId, "the recognition runner was revoked", ct);

    /// <summary>Requeues what the runner holds of these walls: it may not work for them any more.</summary>
    public Task ReleaseRunnerFromWallsAsync(Guid runnerId, List<Guid> walls, CancellationToken ct) =>
        ReleaseHeldAsync(j => j.ClaimedByRunnerId == runnerId && walls.Contains(j.WallId), "the runner was taken off the gym", ct);

    /// <summary>Requeues the recognition jobs the runners of a suspended account held, right away and at no cost.</summary>
    public Task ReleaseOwnerRunnersAsync(Guid ownerUserId, CancellationToken ct) =>
        ReleaseHeldAsync(j => j.ClaimedByRunner!.OwnerUserId == ownerUserId, "the recognition runner's owner was suspended", ct);

    private async Task ReleaseHeldAsync(Expression<Func<RecognitionJob, bool>> heldBy, string why, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var held = await db.RecognitionJobs.AsNoTracking()
            .Where(heldBy)
            .Where(j => j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running)
            .ToListAsync(ct);
        foreach (var job in held)
        {
            await ReleaseAsync(db, job, why, failedBy: null, free: true, ct);
        }
    }
}
