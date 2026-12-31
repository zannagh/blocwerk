// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// A wall's own runners come first: while one that could take a job is online, the server's own runner waits
/// <see cref="RecognitionQueueOptions.OwnHeadStartInteractive"/> (or the background one) before it takes it.
/// </summary>
public sealed partial class RecognitionQueue
{
    /// <summary>Whether one of the wall's own runners is online, not paused, offers <paramref name="kind"/> and is big enough.</summary>
    public async Task<bool> OwnRunnerOnlineAsync(Guid wallId, string kind, CancellationToken ct, int? memoryMb = null)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return (await OwnOnlineAsync(db, [wallId], ct)).Any(
            s => RunnerCapabilities.Has(s.Runner.Capabilities, kind) && (memoryMb ?? 0) <= (s.Runner.MemoryBudgetMb ?? 0));
    }

    /// <summary>
    /// Whether an own runner is going to take the queued job: an able one that did not fail it is online, and within the head
    /// start or free.
    /// </summary>
    public async Task<bool> OwnRunnerWillTakeAsync(RecognitionJob job, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var failed = GpuJobFailedRunners.Parse(job.FailedRunnerIdsJson);
        var able = (await OwnOnlineAsync(db, [job.WallId], ct))
            .Where(s => !failed.Contains(s.RunnerId) && Able(job, s.Runner.Capabilities, s.Runner.MemoryBudgetMb))
            .Select(s => s.RunnerId).ToList();
        if (able.Count == 0 || Now - job.CreatedAt < HeadStartOf(job.Lane))
        {
            return able.Count > 0;
        }

        return await IdleRunners(db).AnyAsync(r => able.Contains(r.Id), ct);
    }

    /// <summary>
    /// The queued jobs <paramref name="runner"/> leaves to their wall's own runner for now: young ones of walls with an able
    /// own runner online, unless it is one of the wall's own itself.
    /// </summary>
    private async Task<List<Guid>> LeftToOwnRunnersAsync(BlocwerkDbContext db, Guid runnerId, CancellationToken ct)
    {
        var now = Now;
        var since = now - (HeadStartOf(RecognitionLane.Background) > HeadStartOf(RecognitionLane.Interactive)
            ? HeadStartOf(RecognitionLane.Background)
            : HeadStartOf(RecognitionLane.Interactive));
        var young = (await db.RecognitionJobs.AsNoTracking()
                .Where(j => j.Status == GpuJobStatus.Queued && j.CreatedAt > since).ToListAsync(ct))
            .Where(j => now - j.CreatedAt < HeadStartOf(j.Lane)).ToList();
        if (young.Count == 0)
        {
            return [];
        }

        var own = await OwnOnlineAsync(db, young.Select(j => j.WallId).Distinct().ToList(), ct);
        return young
            .Where(j => !own.Any(s => s.WallId == j.WallId && s.RunnerId == runnerId)
                        && own.Any(s => s.WallId == j.WallId && Able(j, s.Runner.Capabilities, s.Runner.MemoryBudgetMb)
                                        && !GpuJobFailedRunners.Parse(j.FailedRunnerIdsJson).Contains(s.RunnerId)))
            .Select(j => j.Id).ToList();
    }

    /// <summary>The head start of a lane; a waiting person's stays well inside their claim wait.</summary>
    private TimeSpan HeadStartOf(RecognitionLane lane)
    {
        if (lane != RecognitionLane.Interactive)
        {
            return options.OwnHeadStartBackground;
        }

        var half = options.InteractiveClaimWait / 2;
        return options.OwnHeadStartInteractive < half ? options.OwnHeadStartInteractive : half;
    }

    private Task<List<ServingRunner>> OwnOnlineAsync(BlocwerkDbContext db, List<Guid> walls, CancellationToken ct)
    {
        var online = Now - gpuQueue.Options.OnlineWindow;
        return gpuQueue.Assignments(db)
            .Where(s => walls.Contains(s.WallId) && s.Runner.Scope == RunnerScope.Owned && s.Runner.LastSeenAt >= online && s.Runner.Paused != true)
            .AsNoTracking().ToListAsync(ct);
    }
}
