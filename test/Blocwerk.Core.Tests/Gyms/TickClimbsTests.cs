// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// "Tick climbs" on an activity from Apple Health: the past session opened for its time joins that activity, its ticks go
/// there, and the Health times and numbers stay.
/// </summary>
public sealed class TickClimbsTests
{
    [Fact]
    public async Task APastSessionForAHealthActivitysTime_JoinsIt_AndItsTicksGoThere_HealthStays()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var start = PastBoulderKit.Start.ToUniversalTime();
        var activity = new Activity
        {
            UserId = kit.Climber.Id, StartedAt = start, LastEventAt = start,
            HealthStart = start, HealthEnd = start.AddMinutes(90), Effort = 6, EffortSource = ActivityEffortSource.Health,
        };
        await using (var db = kit.Harness.CreateContext())
        {
            db.Activities.Add(activity);
            await db.SaveChangesAsync();
        }

        var session = await kit.Sessions.OpenPastSessionAsync(kit.World.GymId, null, PastBoulderKit.Start, 90);
        var tick = await PastLoggingKit.AttemptsAs(kit.Harness, PastLoggingKit.Current(kit.Climber))
            .LogPastAttemptAsync(kit.World.BoulderId, AttemptType.Send, session.Id);

        Assert.Equal(activity.Id, session.ActivityId);
        Assert.Equal(activity.Id, tick.ActivityId);
        await using var read = kit.Harness.CreateContext();
        var stored = await read.Activities.IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.UserId == kit.Climber.Id);
        Assert.Equal((start, start.AddMinutes(90), 6), (stored.HealthStart, stored.HealthEnd, stored.Effort));
    }

    [Fact]
    public void OnlyAnActivityWithALengthAndNoTick_OffersTickClimbs()
    {
        static ActivityDetail Detail(int minutes, int boulders) => new(
            Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow), DateTimeOffset.UtcNow, minutes, false,
            Enumerable.Range(0, boulders).Select(_ => new BoulderAttemptSummary("Blue", "6A", AttemptType.Send, 1)).ToList(), [], [], null, null);

        Assert.True(Web.Components.Pages.Sessions.PastSessionPage.OffersTicks(Detail(105, 0)));
        Assert.False(Web.Components.Pages.Sessions.PastSessionPage.OffersTicks(Detail(0, 0)));
        Assert.False(Web.Components.Pages.Sessions.PastSessionPage.OffersTicks(Detail(105, 1)));
        Assert.False(Web.Components.Pages.Sessions.PastSessionPage.OffersTicks(Detail(105, 0) with { Hangboard = [new HangboardSession()] }));
        Assert.False(Web.Components.Pages.Sessions.PastSessionPage.OffersTicks(Detail(105, 0) with { Pullups = [new PullupSession()] }));
    }
}
