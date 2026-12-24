// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>Hangboard sets saved at the same moment on a real database: SQLite has one writer and cannot show it.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresHangboardSetTests
{
    private const int Rounds = 15;

    /// <summary>A duplicated tab has the same key. Without the lock both add to the count they read, and one set is gone.</summary>
    [PostgresFact]
    public async Task TwoTabsSavingAtOnce_LoseNoSet()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var row = await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));

        for (var round = 1; round <= Rounds; round++)
        {
            var at = Noon.AddMinutes(round);
            await AtOnceAsync(h, Set(key, 5 + (round * 0.01), at, row), Set(key, 9 + (round * 0.01), at.AddSeconds(1), row));
            row = Assert.Single(await RowsAsync(h));
            Assert.Equal(1 + (2 * round), row.Sets);
        }

        Assert.Equal(Noon.AddMinutes(Rounds).AddSeconds(1), Assert.Single(await ActivitiesAsync(h)).LastEventAt);
    }

    /// <summary>The same number of pull-ups in both tabs, as is common.</summary>
    [PostgresFact]
    public async Task TwoTabsSavingEqualPullupsAtOnce_LoseNoSet()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var row = await Service(h).AddPullupSetAsync(Pull(key, 5, Noon));

        for (var round = 1; round <= Rounds; round++)
        {
            var set = Pull(key, 5, Noon.AddMinutes(round), row);
            await Task.WhenAll(Task.Run(() => Service(h).AddPullupSetAsync(set)), Task.Run(() => Service(h).AddPullupSetAsync(set)));
            row = Assert.Single(await PullupsAsync(h));
            Assert.Equal((1 + (2 * round), 5 + (10 * round)), (row.Sets, row.Repetitions));
        }
    }

    /// <summary>The first set sent again while the first try is still on its way.</summary>
    [PostgresFact]
    public async Task TheSameFirstSetTwiceAtOnce_IsOneRowWithOneSet()
    {
        using var h = await HarnessAsync();
        for (var round = 0; round < Rounds; round++)
        {
            var set = Set(Guid.NewGuid(), 10.1234567, Noon.AddMinutes(round));
            await AtOnceAsync(h, set, set);
            var row = Assert.Single(await RowsAsync(h), r => r.ClientRequestId == set.Key);
            Assert.Equal(1, row.Sets);
        }

        Assert.Equal(Rounds, (await RowsAsync(h)).Count);
    }

    /// <summary>Discarded in one tab while the other saves: the set is either gone with the rest or starts a new session.</summary>
    [PostgresFact]
    public async Task ASetSavedWhileTheSessionIsDiscarded_LeavesNothingHalf()
    {
        using var h = await HarnessAsync();
        for (var round = 0; round < Rounds; round++)
        {
            var key = Guid.NewGuid();
            var first = await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));
            var next = Set(key, 11, Noon.AddMinutes(1), first);

            await Task.WhenAll(
                Task.Run(() => Service(h).DiscardHangboardSessionsAsync([key])),
                Task.Run(() => Service(h).AddHangboardSetAsync(next)));

            var rows = await RowsAsync(h);
            var activities = await ActivitiesAsync(h);
            Assert.DoesNotContain(rows, r => r.ClientRequestId == key);
            Assert.Equal(rows.Select(r => r.ActivityId!.Value), activities.Select(a => a.Id));
            await Service(h).DiscardHangboardSessionsAsync([next.FreshKey]);
            Assert.Empty(await ActivitiesAsync(h));
        }
    }

    private static Task<HangboardSession[]> AtOnceAsync(WallTestHarness h, params Core.Services.HangboardSet[] sets) =>
        Task.WhenAll(sets.Select(s => Task.Run(() => Service(h).AddHangboardSetAsync(s))));

    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
