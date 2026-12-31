// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Two home walls an account; a gym's walls do not count, app admins have no limit.</summary>
public sealed class HomeWallLimitTests
{
    [Fact]
    public async Task AnAccount_MakesTwoHomeWalls_AndIsRefusedTheThird()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");

        await Walls(h, sam).CreateWallAsync("One", null);
        await Walls(h, sam).CreateWallAsync("Two", null);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => Walls(h, sam).CreateWallAsync("Three", null));
        Assert.Equal(WallService.WallLimitMessage, refused.Message);
    }

    [Fact]
    public async Task AGymsWalls_DoNotCount_AndAnAppAdminHasNoLimit()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Walls.AddRange(Enumerable.Range(0, 3).Select(i => new Wall { Name = $"In the gym {i}", OwnerId = owner.Id, GymId = gymId }));
            await db.SaveChangesAsync();
        }

        await Walls(h, owner).CreateWallAsync("Home", null);
        await Walls(h, owner).CreateWallAsync("Home too", null);

        var admin = await GymKit.AccountAsync(h, "admin", appAdmin: true);
        for (var i = 0; i < 4; i++)
        {
            await Walls(h, admin).CreateWallAsync($"Wall {i}", null);
        }
    }

    internal static WallService Walls(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new WallService(h.DbContextFactory, current, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance);
    }
}
