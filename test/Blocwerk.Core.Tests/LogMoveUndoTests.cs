// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Undo, over random histories: a climb moved somewhere and back is where it was, in the entry it was in, and no entry is
/// made or lost. Only the entry it visited may be wider than before: times are never shrunk.
/// </summary>
public sealed class LogMoveUndoTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task ThereAndBack_LeavesEveryClimbAndEntryAsItWas(int seed)
    {
        var random = new Random(seed);
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var ticks = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            ticks.Add((await TickAsync(h, boulder, Day.AddDays(-random.Next(0, 6)).AddHours(random.Next(-10, 4)).AddMinutes(random.Next(0, 60)))).Id);
        }

        var service = Service(h, h.Owner);
        for (var round = 0; round < 6; round++)
        {
            var tick = ticks[random.Next(ticks.Count)];
            var (climbs, entries) = await SnapshotAsync(h);
            var to = new LogTime(DateTimeOffset.UtcNow.AddDays(-random.Next(1, 30)).AddMinutes(-random.Next(0, 600)), random.Next(2) == 0);
            var moved = await service.MoveAttemptAsync(tick, to);
            if (moved!.OldRemoved)
            {
                continue;
            }

            var back = await service.MoveAttemptAsync(tick, moved.From);

            var (climbsAfter, entriesAfter) = await SnapshotAsync(h);
            Assert.Equal(climbs, climbsAfter);
            Assert.Equal(entries.Keys.Order(), entriesAfter.Keys.Order());
            foreach (var (id, (start, last)) in entries)
            {
                var (startAfter, lastAfter) = entriesAfter[id];
                Assert.True(id == moved.ActivityId ? startAfter <= start && lastAfter >= last : (startAfter, lastAfter) == (start, last), $"entry {id}");
            }

            Assert.Equal(climbs[tick].ActivityId, back!.ActivityId);
        }
    }

    private static async Task<(Dictionary<Guid, (DateTimeOffset At, bool? WallClock, Guid? ActivityId)> Climbs,
        Dictionary<Guid, (DateTimeOffset Start, DateTimeOffset Last)> Entries)> SnapshotAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var climbs = await db.Attempts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => (a.Timestamp, a.TimeIsWallClock, a.ActivityId));
        var entries = await db.Activities.AsNoTracking().ToDictionaryAsync(a => a.Id, a => (a.StartedAt, a.LastEventAt));
        return (climbs, entries);
    }
}
