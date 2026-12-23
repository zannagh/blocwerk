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

        Action<HangboardTotalsRequest>[] wrong =
        [
            b => b.Revision = 0,
            b => b.Sets = 0,
            b => b.EdgeSizeMm = 0,
            b => b.DurationSeconds = 0,
            b => b.DurationSeconds = 1e300,
            b => b.LastSetAt = default(DateTimeOffset),
            b => (b.StartedAt, b.LastSetAt) = (now.AddHours(-25), now),
        ];
        foreach (var change in wrong)
        {
            Assert.IsType<BadRequestObjectResult>(await api.SaveHangboard(Guid.NewGuid(), Body(change)));
        }

        Assert.IsType<BadRequestObjectResult>(await api.SaveHangboard(Guid.Empty, Body(_ => { })));
        Assert.IsType<BadRequestObjectResult>(await api.DiscardHangboard(Guid.Empty));
        Assert.Empty(await HangboardSetKit.RowsAsync(h));
        Assert.IsType<OkObjectResult>(await api.SaveHangboard(Guid.NewGuid(), Body(_ => { })));
    }

    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
