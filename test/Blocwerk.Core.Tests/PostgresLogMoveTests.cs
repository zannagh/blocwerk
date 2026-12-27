// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests;

/// <summary>Moving a climb while another device logs into, or moves out of, the same entry.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresLogMoveTests
{
    private static readonly TimeSpan LongEnoughToFinishIfNotBlocked = TimeSpan.FromSeconds(2);

    [PostgresFact]
    public async Task AClimbStillBeingLoggedIntoTheEntry_IsWaitedFor_AndKeepsTheEntry()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await BoulderAsync(h);
        var tick = await TickAsync(h, boulder, Day);
        await using var other = h.CreateContext();
        await using var logging = await other.Database.BeginTransactionAsync();
        other.Attempts.Add(new Attempt
        {
            UserId = h.Owner.Id, BoulderId = boulder, ActivityId = tick.ActivityId, Type = AttemptType.Attempt, Timestamp = Day.AddMinutes(5),
        });
        await other.SaveChangesAsync();

        var move = Task.Run(() => Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(Day.AddDays(-3))));
        Assert.NotSame(move, await Task.WhenAny(move, Task.Delay(LongEnoughToFinishIfNotBlocked)));
        await logging.CommitAsync();

        var moved = await move;
        Assert.False(moved!.OldRemoved);
        await using var db = h.CreateContext();
        Assert.True(await db.Activities.AnyAsync(a => a.Id == tick.ActivityId));
        Assert.Equal(1, await db.Attempts.CountAsync(a => a.ActivityId == tick.ActivityId));
    }

    [PostgresFact]
    public async Task TwoDevicesMovingTheLastTwoClimbsOut_RemoveTheEntryOnce_WithoutAnError()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await BoulderAsync(h);
        var first = await TickAsync(h, boulder, Day);
        var second = await TickAsync(h, boulder, Day.AddMinutes(10));
        Assert.Equal(first.ActivityId, second.ActivityId);

        var moves = await Task.WhenAll(
            Task.Run(() => Service(h, h.Owner).MoveAttemptAsync(first.Id, At(Day.AddDays(-3)))),
            Task.Run(() => Service(h, h.Owner).MoveAttemptAsync(second.Id, At(Day.AddDays(-5)))));

        Assert.Equal(1, moves.Count(m => m!.OldRemoved));
        await using var db = h.CreateContext();
        Assert.False(await db.Activities.AnyAsync(a => a.Id == first.ActivityId));
        Assert.Equal(2, await db.Activities.CountAsync());
    }
}
