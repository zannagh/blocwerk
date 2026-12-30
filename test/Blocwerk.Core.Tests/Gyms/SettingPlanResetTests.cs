// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Core.Services;
using NSubstitute;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.SettingPlanKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym's plan resets a section by itself, once.</summary>
public sealed class SettingPlanResetTests
{
    [Fact]
    public async Task AtFiveOnTheDay_AndNotBefore_WithNobodyNamed()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var day = Ahead();
        await k.SetAsync(day);

        await k.RunAtAsync(Moment(day).AddMinutes(-1));
        Assert.False(await k.ArchivedAsync(k.World.BoulderId));

        await k.RunAtAsync(Moment(day));
        Assert.True(await k.ArchivedAsync(k.World.BoulderId));
        Assert.Null(await k.PlanAsync());
        var entry = Assert.Single(await SectionOpenEditingTests.LogAsync(h, k.World.GymId), e => e.Type == GymLogType.SectionReset);
        Assert.Equal((Guid.Empty, "1 boulders in Cave"), (entry.ActorId, entry.Details));
    }

    [Fact]
    public async Task DownForTwoDays_OnlyWhatWasThereBeforeThatMorningGoes()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var day = Ahead();
        await k.SetAsync(day);
        var fresh = await SectionKit.BoulderAsync(h, k.World);
        await k.AddedAtAsync(fresh, Moment(day).AddHours(9));

        await k.RunAtAsync(Moment(day).AddDays(2));

        Assert.True(await k.ArchivedAsync(k.World.BoulderId));
        Assert.False(await k.ArchivedAsync(fresh));
    }

    [Theory]
    [InlineData("Europe/Berlin", 2027, 3, 28, "2027-03-28T03:00:00Z")]
    [InlineData("Europe/Berlin", 2027, 10, 31, "2027-10-31T04:00:00Z")]
    [InlineData("America/Havana", 2027, 3, 14, "2027-03-14T09:00:00Z")]
    [InlineData("Australia/Lord_Howe", 2027, 4, 4, "2027-04-03T18:30:00Z")]
    [InlineData("Europe/Berlin", 2027, 1, 14, "2027-01-14T04:00:00Z")]
    public void OnTheDayTheClocksChange_ItIsStillFiveThere(string zone, int year, int month, int day, string utc)
    {
        Assert.Equal(DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture), Moment(new DateOnly(year, month, day), zone));
    }

    [Fact]
    public async Task UndoneOnce_NothingHappensAgain_AndAResetByHandTakesTheDateOff()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var team = SectionOpenEditingTests.As(h, k.World.Moderator);
        var day = Ahead();
        await k.SetAsync(day);
        await k.RunAtAsync(Moment(day));
        var reset = (await team.ListAsync(k.World.SectionId))!.LastReset!;
        await k.SetAsync(Ahead(20));

        await team.UndoResetAsync(k.World.SectionId, reset.At);

        Assert.Null(await k.PlanAsync());
        await k.RunAtAsync(Moment(day).AddDays(30));
        Assert.False(await k.ArchivedAsync(k.World.BoulderId));

        k.Clock.Now = DateTimeOffset.UtcNow;
        await k.SetAsync(Ahead(2));
        await team.ResetAsync(k.World.SectionId);
        Assert.Null(await k.PlanAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InAClosedSectionOrHiddenGym_TheDayPassesWithoutAReset(bool closed)
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var day = Ahead();
        await k.SetAsync(day);
        if (closed)
        {
            await using var db = h.CreateContext();
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == k.World.SectionId).ExecuteUpdateAsync(s => s.SetProperty(w => w.IsActive, false));
        }
        else
        {
            await GymKit.HideAsync(h, k.World.GymId);
        }

        await k.RunAtAsync(Moment(day).AddMinutes(-1));
        Assert.NotNull(await k.PlanAsync());
        await k.RunAtAsync(Moment(day));

        Assert.Null(await k.PlanAsync());
        Assert.False(await k.ArchivedAsync(k.World.BoulderId));
    }

    [Fact]
    public async Task TheDayBefore_TheAdminsAreToldOnce_AndAgainAfterAnotherDayIsSet()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var day = Ahead();
        await k.SetAsync(day);
        var nine = Moment(day.AddDays(-1)).AddHours(4);

        await k.RunAtAsync(nine.AddMinutes(-1));
        await k.RunAtAsync(nine);
        await k.RunAtAsync(nine.AddHours(1));
        await Told(k, 1);

        await k.SetAsync(day);
        await k.RunAtAsync(nine.AddHours(2));
        await Told(k, 1);

        await k.SetAsync(day.AddDays(1));
        await k.RunAtAsync(nine.AddDays(1));
        await Told(k, 2);
    }

    private static Task Told(SettingPlanKit k, int times) =>
        k.Push.Received(times).NotifyResetTomorrowAsync(
            k.World.GymId,
            k.World.SectionId,
            "Cave",
            1,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == k.World.Owner.Id));
}
