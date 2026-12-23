// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Controllers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A session's time and repetitions are totals over all its sets: the score counts each second and rep once.</summary>
public sealed class TrainingScoreTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task ASessionSentToTheApi_ScoresItsTotal_WhateverTheNumberOfSets(int sets)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var progression = Progression(h);
        var api = new MeTrainingController(HangboardSetKit.Service(h), progression);

        await api.SaveHangboard(new SaveHangboardRequest { EdgeSizeMm = 20, AdditionalWeightKg = 10, DurationSeconds = 40, Sets = sets });
        Assert.Equal(30, await ScoreAsync(h, progression), 6); // 40 s x 1.5 for the weight / 2 for the edge

        await api.SavePullups(new SavePullupRequest { Repetitions = 32, AdditionalWeightKg = 5, Sets = sets });
        Assert.Equal(78, await ScoreAsync(h, progression), 6); // and 32 reps x 1.5 for the weight
    }

    [Fact]
    public async Task SetsSavedOneByOne_ScoreTheirSum()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var training = HangboardSetKit.Service(h);
        var at = DateTimeOffset.UtcNow;
        var key = Guid.NewGuid();
        var first = await training.AddPullupSetAsync(HangboardSetKit.Pull(key, 5, at));
        var second = await training.AddPullupSetAsync(HangboardSetKit.Pull(key, 5, at, first));
        await training.AddPullupSetAsync(HangboardSetKit.Pull(key, 5, at, second));

        Assert.Equal(15, await ScoreAsync(h, Progression(h)), 6);
    }

    [Theory]
    [InlineData(1, 1, "1 set, 1 rep")]
    [InlineData(1, 5, "1 set, 5 reps")]
    [InlineData(3, 15, "3 sets, 15 reps in all")]
    public void Pullups_SayTheTotal(int sets, int total, string text) => Assert.Equal(text, TrainingText.Pullups(sets, total));

    [Theory]
    [InlineData(1, 10, "1 set, 10 s")]
    [InlineData(5, 50.2, "5 sets, 50 s in all")]
    public void Hangs_SayTheTotal(int sets, double seconds, string text) =>
        Assert.Equal(text, TrainingText.Hangs(sets, TimeSpan.FromSeconds(seconds)));

    private static ProgressionService Progression(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, h.WallService, NullLogger<ProgressionService>.Instance);

    // The score of the window and the one bucket of the curve, which must agree.
    private static async Task<double> ScoreAsync(WallTestHarness h, ProgressionService progression)
    {
        var result = await progression.GetProgressionForUserAsync(h.Owner.Id, 14, ProgressionGroupBy.Day);
        var bucket = Assert.Single(result.Buckets, b => b.TrainingScore is not null);
        Assert.Equal(result.TrainingScore, bucket.TrainingScore!.Value, 6);
        return result.TrainingScore;
    }
}
