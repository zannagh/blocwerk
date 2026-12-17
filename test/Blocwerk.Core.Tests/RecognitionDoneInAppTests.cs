// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The app's own run after an unserved photo job marks that job as done in the app, so progress counts the photo as done;
/// only when the run succeeds, and only the jobs this run replaced (same wall, ended just before it).
/// </summary>
public class RecognitionDoneInAppTests
{
    [Fact]
    public async Task TheAppsRun_MarksTheUnservedJobsOfItsPhoto_OnlyWhenItSucceeds()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h, new RecognitionQueueOptions { Mode = RecognitionMode.QueueWithFallback });
        var caller = new RecognitionCaller(f.Queue, NullLogger<RecognitionCaller>.Instance);
        using var wall = RecognitionWallScope.Begin(h.WallId);
        using var photo = RecognitionPhotoScope.Begin("abc");
        var failed = await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds);
        await f.Queue.CancelAsync(failed.Id, "no runner took it", default);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => caller.InAppAsync<int>(RecognitionKinds.DetectHolds, () => throw new InvalidOperationException("detector failed")));
        Assert.NotEqual(RecognitionQueue.DoneInAppStage, (await f.RowAsync(failed.Id)).Stage);

        await caller.InAppAsync(RecognitionKinds.DetectHolds, () => Task.FromResult(1));
        Assert.Equal(RecognitionQueue.DoneInAppStage, (await f.RowAsync(failed.Id)).Stage);
    }

    [Fact]
    public async Task TheAppsRun_LeavesTheSamePhotoOnAnotherWall_AndAnEarlierUpload_Alone()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h, new RecognitionQueueOptions { Mode = RecognitionMode.QueueWithFallback });
        var caller = new RecognitionCaller(f.Queue, NullLogger<RecognitionCaller>.Instance);
        var otherWall = await f.Runners.AddWallAsync("other");
        using var photo = RecognitionPhotoScope.Begin("abc");

        var earlier = await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds);
        await f.Queue.CancelAsync(earlier.Id, "no runner took it", default);
        f.Clock.Advance(TimeSpan.FromHours(1));
        var elsewhere = await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds, wallId: otherWall);
        await f.Queue.CancelAsync(elsewhere.Id, "no runner took it", default);
        var current = await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds);
        await f.Queue.CancelAsync(current.Id, "no runner took it", default);

        using (RecognitionWallScope.Begin(h.WallId))
        {
            await caller.InAppAsync(RecognitionKinds.DetectHolds, () => Task.FromResult(1));
        }

        Assert.Equal(RecognitionQueue.DoneInAppStage, (await f.RowAsync(current.Id)).Stage);
        Assert.NotEqual(RecognitionQueue.DoneInAppStage, (await f.RowAsync(elsewhere.Id)).Stage);
        Assert.NotEqual(RecognitionQueue.DoneInAppStage, (await f.RowAsync(earlier.Id)).Stage);
    }

    [Fact]
    public async Task TheAppsRun_WithoutAWallInScope_LogsAWarningAndMarksNothing()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h, new RecognitionQueueOptions { Mode = RecognitionMode.QueueWithFallback });
        var logger = new CapturingLogger<RecognitionCaller>();
        var caller = new RecognitionCaller(f.Queue, logger);
        using var photo = RecognitionPhotoScope.Begin("abc");
        var failed = await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds);
        await f.Queue.CancelAsync(failed.Id, "no runner took it", default);

        await caller.InAppAsync(RecognitionKinds.DetectHolds, () => Task.FromResult(1));

        Assert.NotEqual(RecognitionQueue.DoneInAppStage, (await f.RowAsync(failed.Id)).Stage);
        Assert.Contains(logger.Lines, l => l.Level == LogLevel.Warning && l.Message.Contains("without a wall in scope", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheMarkWindow_IncludesAJobThatEndedExactlyOneWindowBefore_AndNotOneThatEndedEarlier()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h, new RecognitionQueueOptions { Mode = RecognitionMode.QueueWithFallback });
        var caller = new RecognitionCaller(f.Queue, NullLogger<RecognitionCaller>.Instance);
        using var wall = RecognitionWallScope.Begin(h.WallId);
        using var photo = RecognitionPhotoScope.Begin("abc");
        var tooOld = await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds);
        await f.Queue.CancelAsync(tooOld.Id, "no runner took it", default);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        var onTheEdge = await f.EnqueueAsync(RecognitionLane.Interactive, RecognitionKinds.DetectHolds);
        await f.Queue.CancelAsync(onTheEdge.Id, "no runner took it", default);
        f.Clock.Advance(RecognitionQueue.DoneInAppWindow);

        await caller.InAppAsync(RecognitionKinds.DetectHolds, () => Task.FromResult(1));

        Assert.Equal(RecognitionQueue.DoneInAppStage, (await f.RowAsync(onTheEdge.Id)).Stage);
        Assert.NotEqual(RecognitionQueue.DoneInAppStage, (await f.RowAsync(tooOld.Id)).Stage);
    }
}
