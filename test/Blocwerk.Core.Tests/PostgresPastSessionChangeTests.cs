// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LogMoveKit;
using static Blocwerk.Core.Tests.PastChangeKit;

namespace Blocwerk.Core.Tests;

/// <summary>Changing a past session while another device logs a climb into it.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresPastSessionChangeTests
{
    private static readonly TimeSpan LongEnoughToFinishIfNotBlocked = TimeSpan.FromSeconds(2);

    [PostgresFact]
    public async Task AClimbStillBeingLoggedIntoTheSession_IsWaitedFor_AndMovesWithIt()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await BoulderAsync(h);
        var (session, _) = await PastAsync(h, boulder, 10);
        await using var other = h.CreateContext();
        await using var logging = await other.Database.BeginTransactionAsync();
        other.Attempts.Add(new Attempt
        {
            UserId = h.Owner.Id, BoulderId = boulder, ActivityId = session.ActivityId, Type = AttemptType.Attempt,
            Timestamp = Day.AddMinutes(40), TimeIsWallClock = false,
        });
        await other.SaveChangesAsync();

        var change = Task.Run(() => Changes(h, h.Owner).ChangeAsync(session.Id, To, 90));
        Assert.NotSame(change, await Task.WhenAny(change, Task.Delay(LongEnoughToFinishIfNotBlocked)));
        await logging.CommitAsync();

        Assert.Equal(0, (await change)!.Held);
        Assert.Equal([To.AddMinutes(10), To.AddMinutes(40)], await TickTimesAsync(h, session.ActivityId!.Value));
    }

    [PostgresFact]
    public async Task ATickWithPastSessionId_WhileTheSessionMoves_WaitsAndLandsInTheNewWindow()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await BoulderAsync(h);
        var (session, _) = await PastAsync(h, boulder, 10);

        // The change, held open: the entry locked, the session already at its new day.
        await using var changing = h.CreateContext();
        await using var change = await changing.Database.BeginTransactionAsync();
        await ActivityLock.OwnAsync(changing, session.ActivityId!.Value, h.Owner.Id);
        var moved = await changing.ClimbingSessions.SingleAsync(s => s.Id == session.Id);
        (moved.StartedAt, moved.EndedAt) = (To, To.AddMinutes(90));
        await changing.SaveChangesAsync();

        var tick = Task.Run(() => h.AttemptService.LogPastAttemptAsync(boulder, AttemptType.Send, session.Id));
        Assert.NotSame(tick, await Task.WhenAny(tick, Task.Delay(LongEnoughToFinishIfNotBlocked)));
        await change.CommitAsync();

        var logged = await tick;
        Assert.InRange(logged.Timestamp, To, To.AddMinutes(91));
        Assert.Equal(session.ActivityId, logged.ActivityId);
    }
}
