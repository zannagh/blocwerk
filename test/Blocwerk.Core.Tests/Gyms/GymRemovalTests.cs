// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Removal;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Health;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Deleting a gym for good: what goes, and that the climbers' own logs read as before.</summary>
public sealed class GymRemovalTests
{
    [Fact]
    public async Task TheClimbersLog_Statistics_AndRating_ReadAsBefore()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await GymKit.ServiceAs(h, w.Admin).SetHiddenAsync(w.Gym.GymId, true);
        await using (var db = h.CreateContext())
        {
            db.GymMembers.Add(new GymMember { GymId = w.Gym.GymId, UserId = w.Climber.Id, Role = GymRole.Moderator });
            await db.SaveChangesAsync();
        }

        var preview = await GymKit.ServiceAs(h, w.Admin).PreviewDeleteAsync(w.Gym.GymId);
        var before = await LogOfAsync(h, w);

        await GymKit.ServiceAs(h, w.Admin).DeleteAsync(w.Gym.GymId, "Blockhaus");

        Assert.Equal(new GymRemovalPreview("Blockhaus", 1, 2, 1, 1, 1), preview);
        Assert.Equal(before, await LogOfAsync(h, w));
        await using var after = h.CreateContext();
        var bare = await after.Boulders.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((w.Gym.BoulderId, "Red one", "6B+", (string?)null), (bare.Id, bare.Name, bare.Grade, bare.CustomRule));
        Assert.Equal(0, await after.BoulderComments.IgnoreQueryFilters().CountAsync() + await after.BoulderFavorites.IgnoreQueryFilters().CountAsync()
            + await after.GymMembers.IgnoreQueryFilters().CountAsync());
        var wall = await after.Walls.IgnoreQueryFilters().SingleAsync(x => x.Id == w.WallId);
        Assert.Equal(((Guid?)null, false, w.Climber.Id), (wall.GymId, wall.IsPublic, wall.OwnerId));
        Assert.False(await after.Gyms.AnyAsync());
        var row = await after.Gyms.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((string.Empty, (Guid?)w.Admin.Id, true), (row.Address, row.RemovedByUserId, row.RemovedAt is not null));
    }

    [Fact]
    public async Task WithTheNamesRemovedToo_NoNameIsLeft()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);

        await w.RemoveAsync(h, removeNames: true);

        var log = await LogOfAsync(h, w);
        Assert.Contains(GymRemovalNames.Boulder, log, StringComparison.Ordinal);
        Assert.All(["Blockhaus", "Cave", "Red one"], name => Assert.DoesNotContain(name, log, StringComparison.Ordinal));
        await using var db = h.CreateContext();
        Assert.All(await db.GymLog.ToListAsync(), e => Assert.Null(e.Details));
    }

    [Fact]
    public async Task WhenTheLastClimbGoes_TheSweepDropsTheBareBoulderAndSection()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await w.RemoveAsync(h);
        await using var db = h.CreateContext();
        await GymRemovalSweep.RunAsync(db, default);
        Assert.Equal(1, await db.Boulders.IgnoreQueryFilters().CountAsync());

        await db.Attempts.IgnoreQueryFilters().ExecuteDeleteAsync();
        await GymRemovalSweep.RunAsync(db, default);

        Assert.Equal(0, await db.Boulders.IgnoreQueryFilters().CountAsync());
        Assert.False(await db.Walls.IgnoreQueryFilters().AnyAsync(x => x.Id == w.Gym.SectionId));
    }

    [Fact]
    public async Task ADeletedGym_CountsTowardsNobodysThree_AndIsNotDeletedTwice()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await w.RemoveAsync(h);

        await using var db = h.CreateContext();
        Assert.False(await db.Gyms.IgnoreQueryFilters().AnyAsync(g => g.OwnerId == w.Gym.Owner.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => GymKit.ServiceAs(h, w.Admin).DeleteAsync(w.Gym.GymId, "Blockhaus"));
    }

    // What the climber's own pages and the app read of what they logged.
    private static async Task<string> LogOfAsync(WallTestHarness h, RemovedGymWorld w)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(w.Climber);
        var progression = new ProgressionService(h.DbContextFactory, current, Substitute.For<IWallService>(), NullLogger<ProgressionService>.Instance);
        var ascents = await GymKit.AscentsAs(h, w.Climber).ListMineAsync(null, 0, 20);
        var synced = await new HealthTimeService(h.DbContextFactory, current).GetActivitiesAsync(DateTimeOffset.UnixEpoch);
        return JsonSerializer.Serialize(new object?[]
        {
            await progression.GetActivityAsync(w.ActivityId),
            synced,
            await progression.GetProgressionAsync(),
            await progression.GetActivityGridAsync(2),
            ascents.Ascents.Select(a => new { a.Id, a.GymId, a.Grade, a.Type, a.LoggedAt }),
        });
    }
}
