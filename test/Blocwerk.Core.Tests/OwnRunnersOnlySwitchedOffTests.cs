// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Core.Tests.Refresh;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>"Only my own runners": what the server used to do itself and now does not, and says so.</summary>
public class OwnRunnersOnlySwitchedOffTests
{
    [Fact]
    public async Task AColourSuggestion_IsRefused_InWords()
    {
        using var s = await HoldColorScenario.CreateAsync();
        var panel = await s.AddPanelAsync(0);
        var hold = await s.AddHoldAsync(panel, HoldColorScenario.BlueSpot);
        await OnAsync(s.Harness, s.WallId);

        var refused = await Assert.ThrowsAsync<OwnRunners.OwnRunnersOnlyException>(() => s.Service().SuggestMissingAsync(s.WallId));

        Assert.Equal(OwnRunners.OwnRunnersOnlyException.Text, refused.Message);
        Assert.Null((await s.GetAsync(hold)).Color);
    }

    [Fact]
    public async Task ARetrain_IsRefused_AndTheFinishedCaptureStaysAsItWas()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.SplatClient.IsConfigured = true;
        var captureId = await s.StartCaptureAsync(photos: 3);
        await s.Processor.ProcessAsync(captureId, CancellationToken.None);
        await OnAsync(h, h.WallId);

        var problems = await s.Service.RetrainPhotoRealAsync(captureId, SplatQuality.Max);

        Assert.Equal([OwnRunners.OwnRunnersOnlyException.NoCapture], problems);
        await using var db = h.CreateContext();
        Assert.Equal(WallCaptureStatus.Succeeded, (await db.WallCaptures.SingleAsync()).Status);
    }

    [Fact]
    public async Task ARefresh_IsNotSorted_AndBuildsNo3DView()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        await s.SeedWallAsync();
        await using (var first = h.CreateContext())
        {
            // A first setup: with holds on it such a wall takes no update at all (OwnRunnersOnlyWallUpdateTests).
            await first.Holds.IgnoreQueryFilters().ExecuteDeleteAsync();
        }

        await OnAsync(h, h.WallId);
        var id = await s.DropPhotosAsync();

        await s.Service.SortAsync(id);
        await s.RunQueuedAsync();

        var sorted = await s.CurrentAsync();
        Assert.Equal(WallRefreshStatus.ReadyToStart, sorted.Status);
        Assert.Null(Assert.Single(sorted.Picks).PhotoId);
        Assert.Equal(WallRefreshProcessor.NotSorted, sorted.Steps.Single(x => x.Key == RefreshTimeline.Sort).Detail);

        await s.Service.StartAsync(id, [new PanelChoice(0, 0, sorted.Photos[0].PhotoId)]);
        await s.RunQueuedAsync();

        var run = await s.CurrentAsync();
        Assert.Equal(RefreshStepState.Skipped, run.Steps.Single(x => x.Key == RefreshTimeline.Capture).State);
    }

    [Fact]
    public async Task ACaptureQueuedBeforeTheSwitch_IsNotBuiltOnTheServer()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        var captureId = await s.StartCaptureAsync(imported: false);
        await OnAsync(h, h.WallId);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.SingleAsync(c => c.Id == captureId);
        Assert.Equal((WallCaptureStatus.Failed, OwnRunners.OwnRunnersOnlyException.NoCapture), (capture.Status, capture.Error));
        Assert.Empty(s.Client.JsonSubmissions);
        Assert.Empty(s.Client.MultipartSubmissions);
    }

    [Fact]
    public async Task NobodyElsesRunner_ServesTheWall_ForThe3DWorkEither()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var other = await f.AddWallAsync("Other wall");
        var (own, _) = await f.AddRunnerAsync("own", walls: h.WallId);
        var (shared, _) = await f.AddRunnerAsync("shared", shared: true, walls: other);
        await f.ApproveAsync(h.WallId, shared);
        await OnAsync(h, h.WallId);

        await using var db = h.CreateContext();
        var serving = await f.Queue.ServingRunners(db, h.WallId).Select(r => r.Id).ToListAsync();

        Assert.Equal([own.Id], serving);
    }

    private static Task OnAsync(WallTestHarness h, Guid wallId) => OwnOnlySwitch.SetAsync(h, wallId);
}
