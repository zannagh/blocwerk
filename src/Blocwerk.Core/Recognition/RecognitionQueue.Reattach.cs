// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// A runner that restarted while it held a recognition job claims again and gets that job back, instead of idling until
/// its lease runs out. Only a claim silent for half its lease (several missed heartbeats) is handed back, and the new
/// process takes over the claim token, so an old process still alive is refused at its next call. The claim's run
/// deadline stays as it was, so a runner in a crash loop still ends the claim in time. Several processes of the instance
/// runner share one row: one that holds nothing may take over a silent job of the row, never a live sibling's (only its successor does, if the
/// app knows the processes; any other waits for the lease to end).
/// </summary>
public sealed partial class RecognitionQueue
{
    /// <summary>
    /// A silent job <paramref name="runner"/> holds, renewed for it; else null. With <paramref name="ownToken"/> only a job of
    /// this process (its claim token) counts, otherwise any job of the row.
    /// </summary>
    private async Task<RecognitionJob?> ReattachAsync(BlocwerkDbContext db, GpuRunner runner, bool ownToken, CancellationToken ct)
    {
        var now = Now;
        var held = db.RecognitionJobs.AsNoTracking().Where(
            j => j.ClaimedByRunnerId == runner.Id && (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running));
        if (ownToken)
        {
            held = held.Where(j => j.ClaimToken == runner.ClaimToken);
        }

        var job = (await held.ToListAsync(ct))
            .Where(j => IsSilent(j, now) && (ownToken || claimants is null || claimants.MayTakeOver(runner.ClaimToken, j.ClaimToken)))
            .OrderBy(j => j.Lane).FirstOrDefault();
        if (job?.LeaseExpiresAt is not { } lease)
        {
            return null;
        }

        if (!await MayServeAsync(db, runner, job.WallId, ct))
        {
            await ReleaseAsync(db, job, "the runner may no longer serve this wall", failedBy: null, free: true, ct);
            return null;
        }

        var renewed = await db.RecognitionJobs
            .Where(j => j.Id == job.Id && j.Status == job.Status && j.ClaimedByRunnerId == runner.Id && j.LeaseExpiresAt == lease)
            .ExecuteUpdateAsync(
                s => s.SetProperty(j => j.LeaseExpiresAt, now + TimeSpan.FromSeconds(job.LeaseSeconds))
                    .SetProperty(j => j.ClaimToken, GpuJobQueue.Clip(runner.ClaimToken, 64))
                    .SetProperty(j => j.Progress, 0)
                    .SetProperty(j => j.Stage, "is downloading the photos (the runner restarted)"),
                ct);
        if (renewed == 0)
        {
            return null;
        }

        logger.LogInformation("Runner {RunnerId} ({Name}) re-attached to recognition job {JobId} it still held", runner.Id, runner.Name, job.Id);
        return await db.RecognitionJobs.AsNoTracking().FirstAsync(j => j.Id == job.Id, ct);
    }

    /// <summary>Whether the claim has been silent for half its lease and is still within its run deadline (a legacy row without one is).</summary>
    internal static bool IsSilent(RecognitionJob job, DateTimeOffset now) =>
        job.LeaseExpiresAt is { } lease && lease - TimeSpan.FromSeconds(job.LeaseSeconds / 2.0) <= now && !(job.RunDeadlineAt <= now);

    /// <summary>Whether the runner may (still) serve a job of this wall: the instance runner always, any other by the GPU queue's rule.</summary>
    private async Task<bool> MayServeAsync(BlocwerkDbContext db, GpuRunner runner, Guid wallId, CancellationToken ct)
    {
        if (runner.Scope != RunnerScope.Owned && await OwnRunnersOnlyWalls.In(db).AnyAsync(id => id == wallId, ct))
        {
            return false;
        }

        return runner.Scope == RunnerScope.Instance || await gpuQueue.MayServeAsync(db, runner.Id, wallId, ct);
    }
}
