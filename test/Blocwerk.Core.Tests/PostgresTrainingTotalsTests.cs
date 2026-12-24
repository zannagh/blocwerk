// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>Two requests about one session at the same moment: the second runs after the first has looked for the session.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresTrainingTotalsTests
{
    [PostgresFact]
    public async Task ANewerStateThatComesFirst_Stays()
    {
        using var db = PostgresTestDatabase.Create();
        using var h = await HarnessAsync(db);
        var first = Totals(1, 1, 10);
        var between = new BeforeSecondLookup(
            db.ConnectionString, "HangboardSessions", () => Service(h).SaveHangboardTotalsAsync(first with { Revision = 2, Sets = 2 }));

        var saved = await Service(h, between).SaveHangboardTotalsAsync(first);

        Assert.True(between.Ran);
        Assert.Equal((2, 2), (saved!.Sets, saved.Revision));
        Assert.Equal(saved.Id, Assert.Single(await RowsAsync(h)).Id);
        Assert.Single(await ActivitiesAsync(h));
    }

    [PostgresFact]
    public async Task ThrownAwayWhileItIsSaved_ItDoesNotComeBack()
    {
        using var db = PostgresTestDatabase.Create();
        using var h = await HarnessAsync(db);
        var first = Totals(1, 1, 10);
        var between = new BeforeSecondLookup(
            db.ConnectionString, "HangboardSessions", () => Service(h).ThrowAwayHangboardAsync(first.Key));

        Assert.Null(await Service(h, between).SaveHangboardTotalsAsync(first));

        Assert.True(between.Ran);
        Assert.Empty(await RowsAsync(h));
        Assert.Empty(await ActivitiesAsync(h));
    }

    private static HangboardTotals Totals(int revision, int sets, double seconds) => new()
    {
        Key = Guid.NewGuid(),
        Revision = revision,
        Sets = sets,
        EdgeSizeMm = 20,
        AdditionalWeightKg = 0,
        Duration = TimeSpan.FromSeconds(seconds),
        StartedAt = Noon,
        LastSetAt = Noon,
    };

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
