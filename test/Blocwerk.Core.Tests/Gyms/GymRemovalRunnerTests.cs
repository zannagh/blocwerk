// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A deleted gym keeps its row, so what hung on it has to be let go by hand: its runners.</summary>
public sealed class GymRemovalRunnerTests
{
    [Fact]
    public async Task ADeletedGym_HasNoRunnerLinksLeft_AndTheRunnerStays()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        var runner = new GpuRunner { Id = Guid.NewGuid(), OwnerUserId = w.Admin.Id, Name = "gym box", KeyHash = "hash", KeyPrefix = "bwr_test" };
        await using (var db = h.CreateContext())
        {
            db.GpuRunners.Add(runner);
            db.GpuRunnerGyms.Add(new GpuRunnerGym { RunnerId = runner.Id, GymId = w.Gym.GymId });
            await db.SaveChangesAsync();
        }

        await w.RemoveAsync(h);

        await using var after = h.CreateContext();
        Assert.Empty(await after.GpuRunnerGyms.ToListAsync());
        Assert.True(await after.GpuRunners.AnyAsync(r => r.Id == runner.Id));
    }
}
