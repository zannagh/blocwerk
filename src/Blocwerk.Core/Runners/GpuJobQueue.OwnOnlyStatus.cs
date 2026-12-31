// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.OwnRunners;

namespace Blocwerk.Core.Runners;

/// <summary>"Only my own runners" as pages and the app show it.</summary>
public sealed partial class GpuJobQueue
{
    /// <summary>The wall's status. The caller has checked who may see the wall.</summary>
    public async Task<OwnRunnersOnlyStatus> OwnRunnersStatusAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var own = Assignments(db).Where(s => s.Runner.Scope == RunnerScope.Owned);
        return await OwnRunnersOnlyStatus.ReadAsync(db, wallId, Now - options.OnlineWindow, own, ct);
    }

    /// <summary>Whether the wall has live holds. The caller has checked who may see the wall.</summary>
    public async Task<bool> HasLiveHoldsAsync(Guid wallId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return await OwnRunnersOnlyWalls.HasLiveHoldsAsync(db, wallId, ct);
    }

    /// <summary>Whether any wall of the gym has live holds. The caller has checked that it runs the gym.</summary>
    public async Task<bool> GymHasLiveHoldsAsync(Guid gymId, CancellationToken ct)
    {
        foreach (var wallId in await GymWallIdsAsync(gymId, ct))
        {
            if (await HasLiveHoldsAsync(wallId, ct))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether work of any wall of the gym waits for one of its own runners. As above for who may ask.</summary>
    public async Task<bool> GymWorkWaitsAsync(Guid gymId, CancellationToken ct)
    {
        foreach (var wallId in await GymWallIdsAsync(gymId, ct))
        {
            if ((await OwnRunnersStatusAsync(wallId, ct)).Waiting)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<List<Guid>> GymWallIdsAsync(Guid gymId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return await db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId).Select(w => w.Id).ToListAsync(ct);
    }
}
