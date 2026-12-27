// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.LogMoveKit;
using static Blocwerk.Core.Tests.PastChangeKit;

namespace Blocwerk.Core.Tests;

/// <summary>A tick into a past session that Postgres ends for a deadlock is tried again and lands once.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresPastTickDeadlockTests
{
    // Long enough for the tick to hold the old entry and wait for the new one.
    private static readonly TimeSpan TickWaitsForTheNewEntry = TimeSpan.FromMilliseconds(500);

    [PostgresFact]
    public async Task ATickEndedForADeadlock_IsTriedAgain_AndLandsOnceInTheNewEntry()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await BoulderAsync(h);
        var (session, _) = await PastAsync(h, boulder, 10);
        var (oldEntry, newEntry) = (session.ActivityId!.Value, new Activity { UserId = h.Owner.Id, WallId = h.WallId, StartedAt = Day, LastEventAt = Day });
        await AddAsync(h, newEntry);

        // The other side: it relinks the session to the new entry and holds that entry, as the tick reads the session.
        await using var other = h.CreateContext();
        var holding = new TaskCompletionSource();
        var tickContexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [new BeforeFirstRowLock(async () =>
        {
            await using (var relink = h.CreateContext())
            {
                await relink.ClimbingSessions.Where(s => s.Id == session.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.ActivityId, newEntry.Id));
            }

            await other.Database.BeginTransactionAsync();
            await ActivityLock.OwnAsync(other, newEntry.Id, h.Owner.Id);
            holding.SetResult();
        })]);
        var ticks = new AttemptService(tickContexts, h.CurrentUser, NullLogger<AttemptService>.Instance);

        var tick = Task.Run(() => ticks.LogPastAttemptAsync(boulder, AttemptType.Send, session.Id));
        await holding.Task;
        await Task.Delay(TickWaitsForTheNewEntry);

        // Now the other side wants the old entry, which the tick holds: Postgres ends one of the two.
        try
        {
            await ActivityLock.OwnAsync(other, oldEntry, h.Owner.Id);
            await other.Database.CommitTransactionAsync();
        }
        catch (Exception ex) when (Deadlocks.IsDeadlock(ex))
        {
            await other.Database.RollbackTransactionAsync();
        }

        var logged = await tick;
        Assert.Equal(newEntry.Id, logged.ActivityId);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Attempts.CountAsync(a => a.ActivityId == newEntry.Id));
    }
}
