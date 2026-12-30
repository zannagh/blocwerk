// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.SettingPlanKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Who reads what of a gym's plan.</summary>
public sealed class SettingPlanReadTests
{
    [Fact]
    public async Task AClimberReadsTheDates_AndOnlyTheRunnersAreOfferedOne()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await k.SetAsync(Ahead());

        var seen = (await k.As(climber).ReadAsync(k.World.GymId))!;
        var section = Assert.Single(seen.Sections);
        Assert.Equal((false, Ahead(), 1, (ResetSuggestion?)null), (seen.Runs, section.Day!.Value, section.Boulders, section.Suggestion));
        Assert.Equal((SettingPlanTime.UsualFinishBy, Berlin), (section.FinishBy, seen.TimeZoneId));

        await GymKit.HideAsync(h, k.World.GymId);
        Assert.Null(await k.As(climber).ReadAsync(k.World.GymId));
    }

    [Fact]
    public async Task OnTheDay_WhatThePlanArchivedIsSaid_UntilItIsUndone()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var team = SectionOpenEditingTests.As(h, k.World.Moderator);
        var day = Ahead();
        await k.SetAsync(day);
        await k.RunAtAsync(Moment(day));

        // The archive's time is the real one.
        k.Clock.Now = DateTimeOffset.UtcNow;
        Assert.Equal(1, Assert.Single((await k.As(k.World.Moderator).ReadAsync(k.World.GymId))!.Sections).ResetToday);

        await team.UndoResetAsync(k.World.SectionId, (await team.ListAsync(k.World.SectionId))!.LastReset!.At);
        Assert.Equal(0, Assert.Single((await k.As(k.World.Moderator).ReadAsync(k.World.GymId))!.Sections).ResetToday);
    }

    [Fact]
    public async Task TheSuggestionIsAsLongAfterTheLastReset_AsTheTimeBefore()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var team = SectionOpenEditingTests.As(h, k.World.Moderator);
        await team.ResetAsync(k.World.SectionId);
        await MoveBackAsync(h, TimeSpan.FromDays(42));
        await SectionKit.BoulderAsync(h, k.World);
        await team.ResetAsync(k.World.SectionId);
        k.Clock.Now = DateTimeOffset.UtcNow;

        var section = Assert.Single((await k.As(k.World.Moderator).ReadAsync(k.World.GymId))!.Sections);

        Assert.Equal(new ResetSuggestion(Ahead(42), 6), section.Suggestion);
    }

    [Fact]
    public async Task VisitorsReadTheDayAlone()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        await k.SetAsync(Ahead());

        await using var db = h.CreateContext();
        var days = await PublicSettingPlan.DaysAsync(db, k.World.GymId, default);

        Assert.Equal(Ahead(), days[k.World.SectionId]);
        Assert.True(PublicSettingPlan.ShownToVisitors);
        Assert.Equal(Ahead(), Assert.Single(await SectionOpenEditingTests.As(h, k.World.Moderator).SectionsAsync(k.World.GymId)).NextReset);
    }

    // The entry and the boulders share their time, and keep it.
    private static async Task MoveBackAsync(WallTestHarness h, TimeSpan by)
    {
        await using var db = h.CreateContext();
        var entry = await db.GymLog.SingleAsync(e => e.Type == Blocwerk.Core.Enums.GymLogType.SectionReset);
        var at = entry.Timestamp - by;
        await db.Boulders.IgnoreQueryFilters().Where(b => b.ArchivedAt == entry.Timestamp)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.ArchivedAt, at));
        entry.Timestamp = at;
        await db.SaveChangesAsync();
    }
}
