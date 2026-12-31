// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A tick that is being logged while its gym is deleted, on two PostgreSQL connections.</summary>
public sealed class GymRemovalTickPostgresTests
{
    [PostgresFact]
    public async Task ATickUnderWay_IsNotTakenWithItsBoulder()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await RemovedGymWorld.CreateAsync(h);
        var service = GymKit.ServiceAs(h, w.Admin);
        await service.SetHiddenAsync(w.Gym.GymId, true);
        var tick = new Attempt { BoulderId = w.Unlogged, UserId = w.Climber.Id, Type = AttemptType.Send, Timestamp = DateTimeOffset.UtcNow };
        await using var logging = h.CreateContext();
        await using var transaction = await logging.Database.BeginTransactionAsync();
        logging.Attempts.Add(tick);
        await logging.SaveChangesAsync();

        // The boulder had no climb that the delete could see; it has to wait for this one.
        var delete = Task.Run(() => service.DeleteAsync(w.Gym.GymId, "Blockhaus"));
        await Task.WhenAny(delete, Task.Delay(TimeSpan.FromSeconds(3)));
        Assert.False(delete.IsCompleted, "The delete did not wait for the tick");
        await transaction.CommitAsync();
        await delete;

        await using var after = h.CreateContext();
        Assert.True(await after.Attempts.IgnoreQueryFilters().AnyAsync(a => a.Id == tick.Id), "The tick is gone");
        Assert.True(await after.Boulders.IgnoreQueryFilters().AnyAsync(b => b.Id == w.Unlogged));
    }
}
