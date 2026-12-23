// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A set that arrives twice at once, in the one order that saved it twice: the one request finds no session under the key, and
/// the other is done before it goes on. <see cref="PostgresHangboardSetTests"/> meets that order only by luck.
/// </summary>
[Trait("Db", "Postgres")]
public sealed class PostgresFirstSetTwiceTests
{
    [PostgresFact]
    public async Task TheFirstHang_IsOneRowWithOneSet()
    {
        using var db = PostgresTestDatabase.Create();
        using var h = await HarnessAsync(db);
        var set = Set(Guid.NewGuid(), 10.1234567, Noon);

        var between = new BeforeSecondLookup(db.ConnectionString, "HangboardSessions", () => Service(h).AddHangboardSetAsync(set));
        var saved = await Service(h, between).AddHangboardSetAsync(set);

        Assert.True(between.Ran);
        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((saved.Id, set.Key, 1), (row.Id, row.ClientRequestId!.Value, row.Sets));
        Assert.Single(await ActivitiesAsync(h));
    }

    /// <summary>Whichever of the two comes late: the first try, or the one sent again.</summary>
    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFirstPullups_AreOneRowWithOneSet(bool sentAgainIsLate)
    {
        using var db = PostgresTestDatabase.Create();
        using var h = await HarnessAsync(db);
        var set = Pull(Guid.NewGuid(), 5, Noon);

        var between = new BeforeSecondLookup(
            db.ConnectionString, "PullupSessions", () => Service(h).AddPullupSetAsync(set with { SentBefore = !sentAgainIsLate }));
        var saved = await Service(h, between).AddPullupSetAsync(set with { SentBefore = sentAgainIsLate });

        Assert.True(between.Ran);
        var row = Assert.Single(await PullupsAsync(h));
        Assert.Equal((saved.Id, set.Key, 1, 5), (row.Id, row.ClientRequestId!.Value, row.Sets, row.Repetitions));
        Assert.Single(await ActivitiesAsync(h));
    }

    /// <summary>
    /// A session of the day before under the key stays as it is, and the set starts one new session, also when sent twice at
    /// once. No order is forced: both wait for the older session's activity, one after the other.
    /// </summary>
    [PostgresFact]
    public async Task WithAnOlderSessionUnderTheKey_TheSetStartsOneNewSession()
    {
        using var db = PostgresTestDatabase.Create();
        using var h = await HarnessAsync(db);
        var key = Guid.NewGuid();
        await Service(h).AddHangboardSetAsync(Set(key, 10, Noon.AddDays(-1)));
        await Service(h).AddPullupSetAsync(Pull(key, 5, Noon.AddDays(-1)));
        var hang = Set(key, 11, Noon);
        var pull = Pull(key, 6, Noon) with { SentBefore = true };

        await Task.WhenAll(Task.Run(() => Service(h).AddHangboardSetAsync(hang)), Task.Run(() => Service(h).AddHangboardSetAsync(hang)));
        await Task.WhenAll(Task.Run(() => Service(h).AddPullupSetAsync(pull)), Task.Run(() => Service(h).AddPullupSetAsync(pull)));

        Assert.Equal([(key, 1), (hang.FreshKey, 1)], (await RowsAsync(h)).Select(r => (r.ClientRequestId!.Value, r.Sets)));
        Assert.Equal([(key, 1), (pull.FreshKey, 1)], (await PullupsAsync(h)).Select(r => (r.ClientRequestId!.Value, r.Sets)));
    }

    private static TrainingService Service(WallTestHarness h, BeforeSecondLookup contexts) =>
        new(contexts, h.CurrentUser, NullLogger<TrainingService>.Instance);

    private static TrainingService Service(WallTestHarness h) => HangboardSetKit.Service(h);

    private static async Task<WallTestHarness> HarnessAsync(PostgresTestDatabase db)
    {
        var h = new WallTestHarness(db);
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
