// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.OwnRunners;

/// <summary>What a wall's pages and the app say about "only my own runners".</summary>
/// <param name="ByWall">The wall's own switch.</param>
/// <param name="ByGym">Its gym's switch.</param>
/// <param name="Waiting">The switch applies and queued work waits for one of the wall's own runners.</param>
public sealed record OwnRunnersOnlyStatus(bool ByWall, bool ByGym, bool Waiting)
{
    /// <summary>Gets a value indicating whether the server leaves the wall's photos alone.</summary>
    public bool Applies => ByWall || ByGym;

    /// <summary>Reads the status. The caller has checked who may see the wall.</summary>
    /// <param name="db">A context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="onlineSince">A runner seen since then is online.</param>
    /// <param name="ownRunners">The (wall, runner) rows of the walls' own runners.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The status.</returns>
    internal static async Task<OwnRunnersOnlyStatus> ReadAsync(
        BlocwerkDbContext db, Guid wallId, DateTimeOffset onlineSince, IQueryable<Runners.ServingRunner> ownRunners, CancellationToken ct)
    {
        var wall = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId)
            .Select(w => new
            {
                w.OnlyOwnRunners,
                Gym = db.Gyms.IgnoreQueryFilters().Any(g => g.Id == w.GymId && g.OnlyOwnRunners),
            })
            .FirstOrDefaultAsync(ct);
        if (wall is null || (!wall.OnlyOwnRunners && !wall.Gym))
        {
            return new OwnRunnersOnlyStatus(false, false, false);
        }

        var online = await ownRunners.Where(s => s.WallId == wallId && s.Runner.LastSeenAt >= onlineSince && s.Runner.Paused != true)
            .Select(s => new { s.Runner.Capabilities, s.Runner.MemoryBudgetMb }).ToListAsync(ct);
        var recognition = await db.RecognitionJobs.AsNoTracking().Where(j => j.WallId == wallId && j.Status == GpuJobStatus.Queued)
            .Select(j => new { j.Kind, j.RequiredMemoryMb }).ToListAsync(ct);
        var gpu = await db.GpuJobs.AsNoTracking().Where(j => j.WallId == wallId && j.Status == GpuJobStatus.Queued).ToListAsync(ct);

        // Waiting while any queued job has no own runner online that can do it: its kind and its memory.
        var waiting = recognition.Any(j => !online.Any(r => Runners.RunnerCapabilities.Has(r.Capabilities, j.Kind)
                                                             && (j.RequiredMemoryMb ?? 0) <= (r.MemoryBudgetMb ?? 0)))
            || gpu.Any(j => !online.Any(r => Runners.RunnerCapabilities.AllowsJob(r.Capabilities, j)));
        return new OwnRunnersOnlyStatus(wall.OnlyOwnRunners, wall.Gym, waiting);
    }
}
