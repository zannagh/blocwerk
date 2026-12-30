// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using static Blocwerk.Core.Tests.Gyms.SettingPlanKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Who may set a gym's plan, and what is taken.</summary>
public sealed class SettingPlanServiceTests
{
    [Fact]
    public async Task OnlyWhoRunsTheGym_SetsADayAfterToday_InAKnownZone()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var (gym, ids) = (k.World.GymId, new[] { k.World.SectionId });
        var climber = await GymKit.AccountAsync(h, "climber");
        var team = k.As(k.World.Moderator);
        async Task RefusedAsync(string message, DateOnly day, string? zone) =>
            Assert.Equal(message, (await Assert.ThrowsAsync<UserFacingException>(() => team.SetAsync(gym, ids, day, timeZoneId: zone))).Message);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => k.As(climber).SetAsync(gym, ids, Ahead(), timeZoneId: Berlin));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => k.As(climber).ClearAsync(gym, ids));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => team.SetAsync(gym, [Guid.NewGuid()], Ahead(), timeZoneId: Berlin));
        await RefusedAsync(SettingPlanService.ZoneMessage, Ahead(), null);
        await RefusedAsync(SettingPlanService.ZoneMessage, Ahead(), "Mars/Olympus");
        await RefusedAsync(SettingPlanService.ZoneMessage, Ahead(), "W. Europe Standard Time");
        await RefusedAsync(SettingPlanService.DayMessage, Ahead(0), Berlin);
        Assert.Null(await k.PlanAsync());

        await team.SetAsync(gym, ids, Ahead(), new TimeOnly(20, 0), Berlin);
        var plan = (await k.PlanAsync())!;
        Assert.Equal((Ahead(), new TimeOnly(20, 0), k.World.Moderator.Id), (plan.Day, plan.FinishBy!.Value, plan.SetById!.Value));

        // The gym keeps its zone.
        await team.SetAsync(gym, ids, Ahead(5));
        await team.ClearAsync(gym, ids);
        Assert.Null(await k.PlanAsync());
    }

    [Fact]
    public async Task DeletingWhoSetIt_KeepsTheDate_AndDeletingTheSectionTakesIt()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        await k.SetAsync(Ahead());

        h.ActingUser = k.World.Moderator;
        await DeletionFixture.CreateService(h, Substitute.For<IBetaVideoStorage>()).DeleteAsync(k.World.Moderator.Id);

        var plan = (await k.PlanAsync())!;
        Assert.Equal((Ahead(), (Guid?)null), (plan.Day, plan.SetById));

        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == k.World.SectionId).ExecuteDeleteAsync();
        Assert.Null(await k.PlanAsync());
    }

    [Fact]
    public async Task AnotherTimeZone_NeverMakesADateDue_ItIsTakenOffInstead()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var other = (await SectionKit.SectionsAs(h, k.World.Moderator).AddAsync(k.World.GymId, "Slab")).Id;
        var day = Ahead();
        await k.SetAsync(day);

        // The evening before in Berlin: in Auckland that morning has come already.
        k.Clock.Now = Moment(day).AddHours(-11);
        var dropped = await k.As(k.World.Moderator).SetAsync(k.World.GymId, [other], Ahead(10), timeZoneId: "Pacific/Auckland");

        Assert.Equal([k.World.SectionId], dropped);
        Assert.Null(await k.PlanAsync());
        await k.Runner().RunAsync();
        Assert.False(await k.ArchivedAsync(k.World.BoulderId));
    }

    [Fact]
    public async Task AClosedSectionsDate_CanBeMovedAndTakenOff_AndAResetByHandOfAnEmptySectionTakesItToo()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var team = k.As(k.World.Moderator);
        await k.SetAsync(Ahead());
        await SectionKit.SectionsAs(h, k.World.Moderator).SetArchivedAsync(k.World.SectionId, true);

        await team.SetAsync(k.World.GymId, [k.World.SectionId], Ahead(9));
        Assert.Equal(Ahead(9), (await k.PlanAsync())!.Day);
        await team.ClearAsync(k.World.GymId, [k.World.SectionId]);
        Assert.Null(await k.PlanAsync());

        await SectionKit.SectionsAs(h, k.World.Moderator).SetArchivedAsync(k.World.SectionId, false);
        var boulders = SectionOpenEditingTests.As(h, k.World.Moderator);
        await boulders.ResetAsync(k.World.SectionId);
        await k.SetAsync(Ahead());
        Assert.Equal(0, await boulders.ResetAsync(k.World.SectionId));
        Assert.Null(await k.PlanAsync());
    }
}
