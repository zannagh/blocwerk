// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Health;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>What the profile says about Apple Health, and what a wall's tablet never shows or changes.</summary>
public sealed class HealthOffWithoutPhoneTests
{
    private static readonly DateTimeOffset Start = SessionHistoryWorld.Evening;

    [Fact]
    public async Task TheProfile_CountsTheActivitiesThatUseIt_UntilItIsOff()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        Assert.Null(await w.Health().GetUseAsync());
        var used = await w.ClimbAsync();
        w.After(TimeSpan.FromHours(5));
        var own = await w.ClimbAsync();
        var since = await w.Health().SetOptInAsync(true);
        await w.SendAsync(used, Start, Start.AddHours(1), effort: 7);
        await w.Progression.UpdateActivityEffortAsync(own, 3);

        Assert.Equal(new HealthUse(since!.Value, 1), await w.Health().GetUseAsync());

        await w.Health().SetOptInAsync(false);
        Assert.Null(await w.Health().GetUseAsync());
    }

    [Fact]
    public async Task ATablet_CanNeitherReadNorSwitchIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await w.Health().SetOptInAsync(true);
        var tablet = new HealthTimeService(w.Harness.DbContextFactory, User(w), w.Clock, new TabletKioskContext());

        await Assert.ThrowsAsync<InvalidOperationException>(() => tablet.GetUseAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => tablet.SetOptInAsync(false));
        Assert.NotNull(await w.Health().GetOptInAsync());
    }

    [Fact]
    public async Task ATablet_IsNotToldTheEffort_InTheListOrOnTheActivity()
    {
        using var w = await SessionHistoryWorld.CreateAsync();

        // The list ends at the real day; at noon, as a climb over midnight is two activities.
        var yesterdayNoon = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(-12), TimeSpan.Zero);
        w.Clock.Advance(yesterdayNoon - w.Clock.GetUtcNow());
        var id = await w.ClimbAsync();
        await w.Progression.UpdateActivityEffortAsync(id, 7);
        await w.Progression.UpdateActivityRatingAsync(id, 4);
        var tablet = new ProgressionService(
            w.Harness.DbContextFactory, User(w), w.Harness.WallService, NullLogger<ProgressionService>.Instance, new TabletKioskContext());

        var row = Assert.Single(await tablet.GetActivitiesAsync());
        var detail = await tablet.GetActivityAsync(id);
        Assert.Equal((null, null, 4), (row.Effort, row.EffortSource, row.SessionRating));
        Assert.Equal((null, null, 4), (detail!.Effort, detail.EffortSource, detail.SessionRating));
        Assert.Equal((7, ActivityEffortSource.User), (Assert.Single(await w.Progression.GetActivitiesAsync()).Effort, (await w.DetailAsync(id)).EffortSource));
    }

    private static ICurrentUserService User(SessionHistoryWorld w) => MeProfileControllerTests.RealCurrentUser(w.Harness, w.Harness.Owner);
}
