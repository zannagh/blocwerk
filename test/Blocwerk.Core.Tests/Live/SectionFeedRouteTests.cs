// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Live;

/// <summary>A gym section's id on the feed's HTTP routes: who is answered, and when an open stream ends.</summary>
public sealed class SectionFeedRouteTests
{
    [Fact]
    public async Task AClimber_AndABarredOne_AreAnswered()
    {
        await using var f = await StartedAsync();
        var w = await SectionKit.WorldAsync(f.Harness);
        var climber = await GymKit.AccountAsync(f.Harness, "climber");
        f.Caller = climber;

        Assert.Equal(StatusCodes.Status200OK, await StatusAsync(f, w.SectionId));

        // A bar stops taking part, not reading, as on the section's pages.
        await using (var db = f.Harness.CreateContext())
        {
            db.GymBars.Add(new GymBar { GymId = w.GymId, UserId = climber.Id, BarredById = w.Owner.Id });
            await db.SaveChangesAsync();
        }

        Assert.Equal(StatusCodes.Status200OK, await StatusAsync(f, w.SectionId));
    }

    [Fact]
    public async Task ASuspendedReader_AKiosk_AndAnApiKey_AreRefused()
    {
        await using var f = await StartedAsync();
        var w = await SectionKit.WorldAsync(f.Harness);
        f.Caller = await GymKit.AccountAsync(f.Harness, "gone", suspended: true);
        Assert.Equal(StatusCodes.Status403Forbidden, await StatusAsync(f, w.SectionId));

        f.Caller = await GymKit.AccountAsync(f.Harness, "climber");
        // The route does not exist for an ordinary key.
        f.Principal = FeedRouteFixture.ApiKey();
        Assert.Equal(StatusCodes.Status404NotFound, await StatusAsync(f, w.SectionId));

        f.Principal = null;
        f.BindKiosk(f.WallId);
        Assert.Equal(StatusCodes.Status403Forbidden, await StatusAsync(f, w.SectionId));
    }

    [Fact]
    public async Task AnOpenStream_EndsWhenTheSectionCloses()
    {
        await using var f = await StartedAsync(new FeedStreamOptions { AccessRecheck = TimeSpan.FromMilliseconds(100) });
        var w = await SectionKit.WorldAsync(f.Harness);
        f.Caller = await GymKit.AccountAsync(f.Harness, "climber");
        var body = new SseCapture();
        using var aborted = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var request = f.GetAsync(
            FeedEndpoints.StreamRoute, w.SectionId, "?after=" + await f.BeginningAsync(), body, ct: aborted.Token);
        await body.WaitUntilAsync(b => b.Frames.Count > 0);
        Assert.False(request.IsCompleted);

        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        }

        await request.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(aborted.IsCancellationRequested);
        Assert.Contains(body.Frames, x => x.Event == Blocwerk.Contracts.Feed.FeedStreamEvents.Bye);
    }

    private static async Task<FeedRouteFixture> StartedAsync(FeedStreamOptions? options = null)
    {
        var fixture = new FeedRouteFixture(options: options);
        await fixture.StartAsync();
        return fixture;
    }

    private static async Task<int> StatusAsync(FeedRouteFixture f, Guid sectionId) =>
        (await f.WallChangesAsync("?after=" + await f.BeginningAsync(), sectionId)).Response.StatusCode;
}
