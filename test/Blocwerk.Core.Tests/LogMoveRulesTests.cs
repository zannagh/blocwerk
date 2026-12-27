// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Activities;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests;

/// <summary>What cannot be moved where, and climbs in a gym.</summary>
public sealed class LogMoveRulesTests
{
    [Fact]
    public async Task IntoTheFuture_BeforeTwoThousand_OrBeforeTheBoulderWasThere_IsRefused_AndNothingChanges()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var tick = await TickAsync(h, boulder, Day);
        var service = Service(h, h.Owner);

        var future = await Assert.ThrowsAsync<UserFacingException>(() => service.MoveAttemptAsync(tick.Id, At(DateTimeOffset.UtcNow.AddMinutes(10))));
        var early = await Assert.ThrowsAsync<UserFacingException>(() => service.MoveAttemptAsync(tick.Id, At(new DateTimeOffset(1999, 12, 31, 12, 0, 0, TimeSpan.Zero))));
        var before = await Assert.ThrowsAsync<UserFacingException>(() => service.MoveAttemptAsync(tick.Id, At(DateTimeOffset.UtcNow.AddDays(-61))));

        Assert.Equal(
            (LogMoveService.FutureMessage, LogMoveService.TooEarlyMessage, LogMoveService.NotThereMessage),
            (future.Message, early.Message, before.Message));
        var stored = await AttemptAsync(h, tick.Id);
        Assert.Equal((Day, tick.ActivityId), (stored.Timestamp, stored.ActivityId));
    }

    [Fact]
    public async Task SomebodyElsesClimb_IsNotFound_AndStaysWhereItWas()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var tick = await TickAsync(h, boulder, Day);
        var other = await h.AddMemberAsync("other@test", WallRole.Member);

        Assert.Null(await Service(h, other).MoveAttemptAsync(tick.Id, At(Day.AddDays(-2))));
        Assert.Null(await Service(h, other).MoveAscentAsync(tick.Id, At(Day.AddDays(-2))));
        Assert.Equal(Day, (await AttemptAsync(h, tick.Id)).Timestamp);
    }

    [Fact]
    public async Task AGymTick_MovedToADayBeforeItsBoulderWasSet_IsRefused()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await kit.AddAsync(null, (kit.World.BoulderId, AttemptType.Send));
        await kit.ChangeAsync(kit.World.BoulderId, b => b.SetOn = PastBoulderKit.Day);
        var tick = Assert.Single(await kit.LogsAsync());

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => Service(kit.Harness, kit.Climber).MoveAttemptAsync(tick.Id, At(PastBoulderKit.Start.AddDays(-1))));

        Assert.Equal(LogMoveService.NotThereMessage, refused.Message);
        Assert.Equal(session.ActivityId, Assert.Single(await kit.LogsAsync()).ActivityId);
    }

    [Fact]
    public async Task AGymTick_LeavesItsPastSession_WhichStays_AndComesBackWithUndo()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await kit.AddAsync(null, (kit.World.BoulderId, AttemptType.Send));
        var tick = Assert.Single(await kit.LogsAsync());
        var service = Service(kit.Harness, kit.Climber);

        var moved = await service.MoveAttemptAsync(tick.Id, At(PastBoulderKit.Start.AddDays(1)));
        Assert.False(moved!.OldRemoved);
        Assert.NotEqual(session.ActivityId, moved.ActivityId);
        Assert.Contains("at Blockhaus", moved.Message, StringComparison.Ordinal);

        var back = await service.MoveAttemptAsync(tick.Id, moved.From);

        Assert.Equal((session.Id, session.ActivityId!.Value, true), (back!.SessionId, back.ActivityId, back.OldRemoved));
        var stored = Assert.Single(await kit.LogsAsync());
        Assert.Equal((tick.Timestamp, tick.TimeIsWallClock, tick.ActivityId), (stored.Timestamp, stored.TimeIsWallClock, stored.ActivityId));
        Assert.Equal(1, await kit.SessionCountAsync());
    }

    [Fact]
    public async Task AClimbByGrade_JoinsTheGymsPastSessionThatHoldsItsNewTime()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await kit.AddAsync(null);
        var ascent = await GymKit.AscentsAs(kit.Harness, kit.Climber).LogAsync(kit.World.GymId, "6A", AttemptType.Send);

        var moved = await Service(kit.Harness, kit.Climber).MoveAscentAsync(ascent.Id, At(PastBoulderKit.Start.AddMinutes(30)));

        Assert.Equal((session.Id, session.ActivityId!.Value, true), (moved!.SessionId, moved.ActivityId, moved.OldRemoved));
        await using var db = kit.Harness.CreateContext();
        var stored = await db.GymAscents.SingleAsync();
        Assert.Equal((PastBoulderKit.Start.AddMinutes(30), session.ActivityId), (stored.LoggedAt, stored.ActivityId));
    }

    [Fact]
    public async Task AClimbByGradeWithoutAGym_GoesToItsNewDay_AloneAtNoPlace()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        await kit.AddAsync(null);
        var ascent = await GymKit.AscentsAs(kit.Harness, kit.Climber).LogAsync(null, "6A", AttemptType.Send);
        var to = DateTimeOffset.UtcNow.AddDays(-2);

        var moved = await Service(kit.Harness, kit.Climber).MoveAscentAsync(ascent.Id, At(to));

        Assert.Null(moved!.SessionId);
        Assert.Equal($"Moved to {LogMoveTests.Short(to)}.", moved.Message.Split(" The entry")[0]);
        Assert.Equal((to, to), ((await ActivityAsync(kit.Harness, moved.ActivityId))!.StartedAt, (await ActivityAsync(kit.Harness, moved.ActivityId))!.LastEventAt));
    }
}
