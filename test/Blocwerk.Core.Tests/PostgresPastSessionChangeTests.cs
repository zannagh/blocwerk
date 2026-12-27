// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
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
}
