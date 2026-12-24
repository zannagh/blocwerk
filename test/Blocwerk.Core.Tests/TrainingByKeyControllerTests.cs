// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>What the by-key training routes answer, and what they refuse.</summary>
public sealed class TrainingByKeyControllerTests
{
    [Fact]
    public async Task SaveThenThrowAwayThenALateSave_Answer200_204_410()
    {
        using var h = await HarnessAsync();
        var api = new MeTrainingByKeyController(HangboardSetKit.Service(h));
        var key = Guid.NewGuid();
        var body = new PullupTotalsRequest { Revision = 1, Repetitions = 8, Sets = 1, AdditionalWeightKg = 2.5 };

        var saved = Assert.IsType<PullupSessionResponse>(Assert.IsType<OkObjectResult>(await api.SavePullups(key, body)).Value);
        Assert.Equal((8, 1, 2.5), (saved.Repetitions, saved.Sets, saved.AdditionalWeightKg));
        Assert.IsType<NoContentResult>(await api.DiscardPullups(key));
        Assert.Equal(410, Assert.IsType<ObjectResult>(await api.SavePullups(key, body)).StatusCode);
        Assert.IsType<NoContentResult>(await api.DiscardHangboard(Guid.NewGuid()));
    }

    [Fact]
    public async Task AHangboardBodyThatIsNoSession_IsRefused()
    {
        using var h = await HarnessAsync();
        var api = new MeTrainingByKeyController(HangboardSetKit.Service(h));
        var now = DateTimeOffset.UtcNow;
        HangboardTotalsRequest Body(Action<HangboardTotalsRequest> change)
        {
            var body = new HangboardTotalsRequest { Revision = 1, EdgeSizeMm = 20, DurationSeconds = 10, Sets = 1 };
            change(body);
            return body;
        }

        (Action<HangboardTotalsRequest> Change, string Why)[] wrong =
        [
            (b => b.Revision = 0, "revision must be positive."),
            (b => b.Sets = 0, "There is no finished set in it."),
            (b => b.EdgeSizeMm = 0, "The edge must be at least 1 mm deep."),
            (b => b.DurationSeconds = 0, "The hanging time must be more than 0 seconds."),
            (b => b.DurationSeconds = 1e300, "The hanging time must be at most 24 hours."),
            (b => b.LastSetAt = default(DateTimeOffset), "The date of its sets cannot be right."),
            (b => (b.StartedAt, b.LastSetAt) = (now.AddHours(-25), now), "Its first and last set must be at most 24 hours apart."),
        ];
        foreach (var (change, why) in wrong)
        {
            Assert.Equal(why, Why(await api.SaveHangboard(Guid.NewGuid(), Body(change))));
        }

        Assert.IsType<BadRequestObjectResult>(await api.SaveHangboard(Guid.Empty, Body(_ => { })));
        Assert.IsType<BadRequestObjectResult>(await api.DiscardHangboard(Guid.Empty));
        Assert.Empty(await HangboardSetKit.RowsAsync(h));
        Assert.IsType<OkObjectResult>(await api.SaveHangboard(Guid.NewGuid(), Body(_ => { })));
    }

    [Fact]
    public async Task APullupBodyThatIsNoSession_IsRefusedInPlainWords()
    {
        using var h = await HarnessAsync();
        var api = new MeTrainingByKeyController(HangboardSetKit.Service(h));

        var noSet = new PullupTotalsRequest { Revision = 1, Repetitions = 5, Sets = 0 };
        var noPullup = new PullupTotalsRequest { Revision = 1, Repetitions = 0, Sets = 1 };

        Assert.Equal("There is no finished set in it.", Why(await api.SavePullups(Guid.NewGuid(), noSet)));
        Assert.Equal("There is no pull-up in it.", Why(await api.SavePullups(Guid.NewGuid(), noPullup)));
    }

    private static string Why(IActionResult answer) =>
        Assert.IsType<ApiErrorResponse>(Assert.IsType<BadRequestObjectResult>(answer).Value).Message;

    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
