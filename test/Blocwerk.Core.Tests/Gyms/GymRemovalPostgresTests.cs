// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Deleting a large gym on PostgreSQL: its foreign keys hold, the climbs stay, and it is quick.</summary>
public sealed class GymRemovalPostgresTests(ITestOutputHelper output)
{
    private const int Boulders = 500;
    private const int Attempts = 5000;

    [PostgresFact]
    public async Task ALargeGym_IsStripped_AndEveryClimbStays()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await RemovedGymWorld.CreateAsync(h);
        await FillAsync(h, w);

        var watch = Stopwatch.StartNew();
        await w.RemoveAsync(h);
        output.WriteLine($"Hide and delete of {Boulders} boulders and {Attempts} climbs took {watch.ElapsedMilliseconds} ms");

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Took {watch.ElapsedMilliseconds} ms");
        await using var db = h.CreateContext();
        Assert.Equal(Attempts + 1, await db.Attempts.IgnoreQueryFilters().CountAsync());
        Assert.Equal((Boulders / 2) + 1, await db.Boulders.IgnoreQueryFilters().CountAsync());
        Assert.False(await db.Gyms.AnyAsync());
    }

    // Half of the boulders are climbed, so half go and half stay as bare rows.
    private static async Task FillAsync(WallTestHarness h, RemovedGymWorld w)
    {
        await using var db = h.CreateContext();
        var boulders = Enumerable.Range(0, Boulders)
            .Select(n => new Boulder { WallId = w.Gym.SectionId, Name = $"Problem {n}", CreatedByUserId = w.Gym.Moderator.Id }).ToList();
        db.Boulders.AddRange(boulders);
        db.Attempts.AddRange(Enumerable.Range(0, Attempts).Select(n => new Attempt
        {
            BoulderId = boulders[n % (Boulders / 2)].Id, UserId = w.Climber.Id, Type = AttemptType.Attempt,
            Timestamp = DateTimeOffset.UtcNow.AddMinutes(-n),
        }));
        db.BoulderComments.AddRange(boulders.Select(b => new BoulderComment { BoulderId = b.Id, UserId = w.Climber.Id, Text = "Nice" }));
        await db.SaveChangesAsync();
    }
}
