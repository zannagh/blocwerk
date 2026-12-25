// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym as somebody's home: one home only, a gym they may see, and no longer theirs once it is hidden from them.</summary>
public sealed class GymHomeTests
{
    [Fact]
    public async Task EachHome_ClearsTheOther_AndClearingOneLeavesTheOtherAlone()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, _) = await GymKit.GymAsync(h);
        var users = MeProfileControllerTests.RealCurrentUser(h, h.Owner);

        await users.SetHomeWallAsync(h.WallId);
        await users.SetHomeGymAsync(gymId);
        Assert.Equal((null, gymId), await HomeAsync(h, h.Owner));

        await users.SetHomeWallAsync(null);
        Assert.Equal((null, gymId), await HomeAsync(h, h.Owner));

        await users.SetHomeWallAsync(h.WallId);
        Assert.Equal((h.WallId, null), await HomeAsync(h, h.Owner));

        await users.SetHomeGymAsync(null);
        Assert.Equal((h.WallId, null), await HomeAsync(h, h.Owner));
    }

    [Fact]
    public async Task AHiddenOrUnknownGym_IsRefused_ButNotToItsPeople()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var moderator = await GymKit.AccountAsync(h, "mod");
        var appAdmin = await GymKit.AccountAsync(h, "boss", appAdmin: true);
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        await GymKit.HideAsync(h, gymId);
        var users = MeProfileControllerTests.RealCurrentUser(h, h.Owner);
        await users.SetHomeWallAsync(h.WallId);

        await Assert.ThrowsAsync<GymNotVisibleException>(() => users.SetHomeGymAsync(gymId));
        await Assert.ThrowsAsync<GymNotVisibleException>(() => users.SetHomeGymAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<GymNotVisibleException>(() => MeProfileControllerTests.RealCurrentUser(h, appAdmin).SetHomeGymAsync(gymId));
        Assert.Equal((h.WallId, null), await HomeAsync(h, h.Owner));

        await MeProfileControllerTests.RealCurrentUser(h, moderator).SetHomeGymAsync(gymId);
        Assert.Equal((null, gymId), await HomeAsync(h, moderator));
    }

    [Fact]
    public async Task HidingAGym_ClearsItForClimbers_NotForItsPeople_AndTellsTheirDevices()
    {
        using var h = new WallTestHarness();
        var moderator = await GymKit.AccountAsync(h, "mod");
        var climber = await GymKit.AccountAsync(h, "climber");
        var appAdmin = await GymKit.AccountAsync(h, "boss", appAdmin: true);
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        await SetAsync(h, gymId, climber, appAdmin, owner, moderator);

        await GymKit.ServiceAs(h, appAdmin).SetHiddenAsync(gymId, true);

        Assert.Null((await HomeAsync(h, climber)).Gym);
        Assert.Null((await HomeAsync(h, appAdmin)).Gym);
        Assert.Equal(gymId, (await HomeAsync(h, owner)).Gym);
        Assert.Equal(gymId, (await HomeAsync(h, moderator)).Gym);
        await using var db = h.CreateContext();
        var told = await db.WallChanges.IgnoreQueryFilters().Where(c => c.Kind == FeedKinds.UserProfile).Select(c => c.AudienceUserId).ToListAsync();
        Assert.Contains(climber.Id, told);
        Assert.DoesNotContain(moderator.Id, told);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task LosingTheRole_TakesAHiddenGymAway_ButNotAShownOne(bool hidden, bool kept)
    {
        using var h = new WallTestHarness();
        var moderator = await GymKit.AccountAsync(h, "mod");
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));
        await SetAsync(h, gymId, moderator);
        if (hidden)
        {
            await GymKit.HideAsync(h, gymId);
        }

        await GymKit.ServiceAs(h, owner).RemoveMemberAsync(gymId, moderator.Id);

        Assert.Equal(kept ? gymId : null, (await HomeAsync(h, moderator)).Gym);
    }

    [Fact]
    public async Task ErasingTheOnlyAdmin_TakesTheGymAwayAsHome_FromThemAndTheClimbers()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var climber = await GymKit.AccountAsync(h, "climber");
        var (gymId, owner) = await GymKit.GymAsync(h);
        await SetAsync(h, gymId, climber, owner);
        h.ActingUser = owner;

        Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(owner.Id));

        Assert.Null((await HomeAsync(h, owner)).Gym);
        Assert.Null((await HomeAsync(h, climber)).Gym);
    }

    internal static async Task SetAsync(WallTestHarness h, Guid gymId, params User[] people)
    {
        foreach (var person in people)
        {
            await using var db = h.CreateContext();
            await db.Users.IgnoreQueryFilters().Where(u => u.Id == person.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.HomeGymId, gymId));
        }
    }

    internal static async Task<(Guid? Wall, Guid? Gym)> HomeAsync(WallTestHarness h, User user)
    {
        await using var db = h.CreateContext();
        var row = await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == user.Id);
        return (row.HomeWallId, row.HomeGymId);
    }
}
