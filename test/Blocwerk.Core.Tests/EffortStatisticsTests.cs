// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Activities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>Average effort and load: what counts, what is left out, and that Health's ratings wait for their own yes.</summary>
public sealed class EffortStatisticsTests
{
    private static readonly DateTimeOffset Start = SessionHistoryWorld.Evening;

    [Fact]
    public async Task UnratedIsLeftOut_NotTakenForZero()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        Assert.Equal((null, null, 0, 0), Numbers(await Statistics(w).GetAsync()));
        await AddAsync(w, daysAgo: 1, minutes: 60, effort: 8);
        await AddAsync(w, daysAgo: 2, minutes: 90, effort: 4);
        await AddAsync(w, daysAgo: 3, minutes: 120, effort: null);

        Assert.Equal((6.0, (8 * 60) + (4 * 90), 2, 3), Numbers(await Statistics(w).GetAsync()));
    }

    [Fact]
    public async Task EachPeriodHasItsOwn_AndOneWithoutARatingIsAGap()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await SetViewAsync(w, 14, ProgressionGroupBy.Day);
        await AddAsync(w, daysAgo: 1, minutes: 60, effort: 8);
        await AddAsync(w, daysAgo: 3, minutes: 60, effort: null);
        await AddAsync(w, daysAgo: 20, minutes: 60, effort: 9);

        var found = await Statistics(w).GetAsync();

        Assert.Equal((14, ProgressionGroupBy.Day, 15), (found.WindowDays, found.GroupBy, found.Periods.Count));
        var today = DateOnly.FromDateTime(Start.UtcDateTime);
        Assert.Equal((8.0, 480, 1, 1), Numbers(found.Periods.Single(p => p.Start == today.AddDays(-1))));
        Assert.Equal((null, null, 0, 1), Numbers(found.Periods.Single(p => p.Start == today.AddDays(-3))));
        Assert.Equal((null, null, 0, 0), Numbers(found.Periods.Single(p => p.Start == today)));
        Assert.Equal(2, found.Activities);
    }

    [Fact]
    public async Task RatingsFromHealth_CountOnlyAfterTheirOwnYes_UntilItIsTakenBack()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await w.Health().SetOptInAsync(true);
        await AddAsync(w, daysAgo: 1, minutes: 60, effort: 8, ActivityEffortSource.Health);
        await AddAsync(w, daysAgo: 2, minutes: 60, effort: 4);

        var before = await Statistics(w).GetAsync();
        Assert.Equal((4.0, 240, 1, 2), Numbers(before));
        Assert.Equal(1, before.HealthRatingsLeftOut);

        var yes = Assert.IsType<HealthOptInResponse>(Assert.IsType<OkObjectResult>(await SetAsync(w, true)).Value);
        Assert.Equal(Start, yes.RatingsCountSince);
        w.After(TimeSpan.FromHours(1));
        await SetAsync(w, true);
        Assert.Equal(Start, (await w.Health().GetUseAsync())!.RatingsCountSince);
        var after = await Statistics(w).GetAsync();
        Assert.Equal((6.0, 720, 2, 2), Numbers(after));
        Assert.Equal(0, after.HealthRatingsLeftOut);

        await SetAsync(w, false);
        Assert.Equal((4.0, 240, 1, 2), Numbers(await Statistics(w).GetAsync()));
    }

    [Fact]
    public async Task WithoutTheOptIn_ThereIsNothingToAllow_AndOptingOutTakesTheYesBack()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        Assert.Equal("notEnabled", HealthWorld.Reason(await SetAsync(w, true)));
        Assert.IsType<OkObjectResult>(await SetAsync(w, false));

        await w.Health().SetOptInAsync(true);
        await SetAsync(w, true);
        await w.Health().SetOptInAsync(false);
        await w.Health().SetOptInAsync(true);

        Assert.Null((await w.Health().GetUseAsync())!.RatingsCountSince);
    }

    [Fact]
    public async Task OnlyOnesOwnCount_AndATabletIsRefused()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var other = await MeProfileControllerTests.AddUserAsync(w.Harness, "other@test");
        await AddAsync(w, daysAgo: 1, minutes: 60, effort: 8);

        Assert.Equal(0, (await Statistics(w, other).GetAsync()).Activities);
        var tablet = new EffortStatisticsService(
            w.Harness.DbContextFactory, MeProfileControllerTests.RealCurrentUser(w.Harness, w.Harness.Owner), w.Clock, new TabletKioskContext());
        await Assert.ThrowsAsync<InvalidOperationException>(() => tablet.GetAsync());
    }

    [Fact]
    public async Task ThePhoneGetsTheSameNumbers()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await AddAsync(w, daysAgo: 1, minutes: 60, effort: 7);

        var answer = Assert.IsType<EffortStatisticsResponse>(
            Assert.IsType<OkObjectResult>(await new MeEffortStatisticsController(Statistics(w)).Get()).Value);

        Assert.Equal((7.0, 420, 1, 1, 0), (answer.AverageEffort, answer.Load, answer.Rated, answer.Activities, answer.HealthRatingsLeftOut));
        Assert.Equal(420, Assert.Single(answer.Periods, p => p.Load is not null).Load);
    }

    private static (double? Average, int? Load, int Rated, int Activities) Numbers(EffortStatistics s) =>
        (s.AverageEffort, s.Load, s.Rated, s.Activities);

    private static (double? Average, int? Load, int Rated, int Activities) Numbers(EffortPeriod p) =>
        (p.AverageEffort, p.Load, p.Rated, p.Activities);

    private static EffortStatisticsService Statistics(SessionHistoryWorld w, User? user = null) =>
        new(w.Harness.DbContextFactory, MeProfileControllerTests.RealCurrentUser(w.Harness, user ?? w.Harness.Owner), w.Clock);

    private static Task<IActionResult> SetAsync(SessionHistoryWorld w, bool enabled) =>
        w.Phone().SetRatingsCount(new HealthOptInRequest { Enabled = enabled });

    private static async Task SetViewAsync(SessionHistoryWorld w, int days, ProgressionGroupBy groupBy)
    {
        await using var db = w.Harness.CreateContext();
        var user = db.Users.Single(u => u.Id == w.Harness.Owner.Id);
        (user.ProgressionWindowDays, user.ProgressionGroupBy) = (days, groupBy);
        await db.SaveChangesAsync();
        (w.Harness.Owner.ProgressionWindowDays, w.Harness.Owner.ProgressionGroupBy) = (days, groupBy);
    }

    private static async Task AddAsync(
        SessionHistoryWorld w, int daysAgo, int minutes, int? effort, ActivityEffortSource source = ActivityEffortSource.User)
    {
        await using var db = w.Harness.CreateContext();
        var start = Start.AddDays(-daysAgo);
        db.Activities.Add(new Activity
        {
            UserId = w.Harness.Owner.Id,
            StartedAt = start,
            LastEventAt = start,
            DurationMinutes = minutes,
            Effort = effort,
            EffortSource = effort is null ? null : source,
        });
        await db.SaveChangesAsync();
    }
}
