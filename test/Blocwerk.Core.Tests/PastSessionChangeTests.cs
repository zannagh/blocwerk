// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Gyms;
using static Blocwerk.Core.Tests.LogMoveKit;
using static Blocwerk.Core.Tests.PastChangeKit;

namespace Blocwerk.Core.Tests;

/// <summary>Changing the day, start or length of a session added afterwards: its climbs and its entry move with it.</summary>
public sealed class PastSessionChangeTests
{
    [Fact]
    public async Task ToAnotherDay_ItsClimbsKeepTheirDistanceFromTheStart_AndTheEntryFollows()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10, 50);

        var changed = await Changes(h, h.Owner).ChangeAsync(session.Id, To, 90);

        Assert.NotNull(changed);
        Assert.Equal((0, true), (changed.Held, changed.CanUndo));
        Assert.Equal((Day, 120), (changed.FromStart, changed.FromMinutes));
        Assert.Equal((To, To.AddMinutes(90)), (changed.Session.StartedAt, changed.Session.EndedAt!.Value));
        var stored = await StoredAsync(h, session.Id);
        Assert.Equal((To, To.AddMinutes(90)), (stored.StartedAt, stored.EndedAt!.Value));
        Assert.Equal([To.AddMinutes(10), To.AddMinutes(50)], await TickTimesAsync(h, session.ActivityId!.Value));
        var entry = await ActivityAsync(h, session.ActivityId.Value);
        Assert.Equal((To, To.AddMinutes(90)), (entry!.StartedAt, entry.LastEventAt));
        Assert.StartsWith("Moved to ", changed.Message, StringComparison.Ordinal);
        Assert.EndsWith(", 10:00 – 11:30.", changed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AShorterEnd_HoldsTheClimbsAfterIt_InTheirOrder_AndNoUndo()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10, 50, 70);

        var changed = await Changes(h, h.Owner).ChangeAsync(session.Id, To, 30);

        Assert.Equal((2, false), (changed!.Held, changed.CanUndo));
        var end = To.AddMinutes(30);
        Assert.Equal([To.AddMinutes(10), end, end.AddMilliseconds(1)], await TickTimesAsync(h, session.ActivityId!.Value));
        Assert.Equal(end.AddMilliseconds(1), (await ActivityAsync(h, session.ActivityId.Value))!.LastEventAt);
        Assert.EndsWith(" 2 climbs were after the new end and now sit at it.", changed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_WithTheAnswersFrom_PutsEverythingBack()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10, 50);
        await ChangeActivityAsync(h, session.ActivityId!.Value, a => (a.DurationMinutes, a.LastEventAt) = (120, Day.AddMinutes(120)));
        var changes = Changes(h, h.Owner);

        var changed = await changes.ChangeAsync(session.Id, To, 90);
        Assert.Equal(90, (await ActivityAsync(h, session.ActivityId.Value))!.DurationMinutes);
        var undone = await changes.ChangeAsync(session.Id, changed!.FromStart, changed.FromMinutes);

        Assert.Equal((0, To, 90), (undone!.Held, undone.FromStart, undone.FromMinutes));
        var stored = await StoredAsync(h, session.Id);
        Assert.Equal((Day, Day.AddMinutes(120)), (stored.StartedAt, stored.EndedAt!.Value));
        Assert.Equal([Day.AddMinutes(10), Day.AddMinutes(50)], await TickTimesAsync(h, session.ActivityId.Value));
        var entry = await ActivityAsync(h, session.ActivityId.Value);
        Assert.Equal((Day, Day.AddMinutes(120), (int?)120), (entry!.StartedAt, entry.LastEventAt, entry.DurationMinutes));
    }

    [Fact]
    public async Task ASessionWithoutClimbs_Moves()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var session = await SessionAsync(h, Day, TimeSpan.FromHours(2), addedAfterwards: true);

        var changed = await Changes(h, h.Owner).ChangeAsync(session.Id, To, 60);

        Assert.Equal(0, changed!.Held);
        Assert.Equal(To.AddMinutes(60), (await StoredAsync(h, session.Id)).EndedAt);
    }

    [Fact]
    public async Task AnotherClimbersSession_OrOneStillLive_IsNotFound()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        var other = await GymKit.AccountAsync(h, "other");
        var live = new ClimbingSession { UserId = h.Owner.Id, WallId = h.WallId, StartedAt = DateTimeOffset.UtcNow.AddMinutes(-30), AddedAfterwards = true };
        await AddAsync(h, live);

        Assert.Null(await Changes(h, other).ChangeAsync(session.Id, To, 60));
        Assert.Null(await Changes(h, h.Owner).ChangeAsync(live.Id, To, 60));
        Assert.Equal(Day, (await StoredAsync(h, session.Id)).StartedAt);
    }
}
