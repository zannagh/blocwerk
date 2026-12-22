// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>What a stopped wall update keeps and shows as its reason: our own sentence, never a database's text or a path.</summary>
public class WallRefreshFailureTextTests
{
    private const string Ours = "An earlier run could not line these photos up.";

    /// <summary>What a step can end with, and the reason kept.</summary>
    public static TheoryData<Exception, string> Failures => new()
    {
        { new UserFacingException(Ours), Ours },
        { Unavailable(ImageRecognitionUnavailableException.BusyMessage), ImageRecognitionUnavailableException.BusyMessage },
        { Unavailable(ImageRecognitionUnavailableException.QueueMessage), ImageRecognitionUnavailableException.QueueMessage },
        { Unavailable(ImageRecognitionUnavailableException.DisabledMessage), ImageRecognitionUnavailableException.DisabledMessage },
        { Unavailable(ImageRecognitionUnavailableException.WorkerNotRunningMessage), ImageRecognitionUnavailableException.WorkerNotRunningMessage },
        { new InvalidOperationException("relation \"Holds\""), UserFacingException.GenericMessage },
        { new IOException("/data/captures/1.jpg"), UserFacingException.GenericMessage },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AStoppedUpdate_SaysWhy(Exception error, string expected)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        await s.SeedWallAsync();
        var failing = Substitute.For<IWallBigUpdateService>();
        failing.StageAsync(default, default!).ThrowsAsyncForAnyArgs(error);
        s.Decorate = actors => actors with { BigUpdate = failing };

        var view = await s.PrepareAsync();

        Assert.Equal(WallRefreshStatus.Failed, view.Status);
        Assert.Equal(expected, view.Error);
        Assert.Contains(view.Steps, step => step.Detail == expected);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task ACaptureThatCannotStart_SaysWhy(Exception error, string expected)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        await s.SeedWallAsync();
        await s.Service.BeginAsync(h.WallId);
        var captures = Captures();
        captures.StartAsync(default, default, default).ThrowsAsyncForAnyArgs(error);

        Assert.Equal($"The 3D capture could not start: {expected} The panel update goes ahead.", await CaptureStepAsync(h, s, captures));
    }

    [Fact]
    public async Task AVideoThatCannotBeUsed_IsSaid_WithoutItsPath()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        s.Capture.SplatClient.IsConfigured = true;
        await s.SeedWallAsync();
        var view = await s.Service.BeginAsync(h.WallId);
        await s.Service.AddVideoAsync(view.Id, "walk.mp4", new MemoryStream([1, 2, 3]), CancellationToken.None);
        var captures = Captures();
        captures.AddVideoAsync(default, default!, default!, default).ThrowsAsyncForAnyArgs(new IOException("/data/captures/walk.mp4"));

        Assert.Equal(
            $"3D capture started. The video was not used: {UserFacingException.GenericMessage}",
            await CaptureStepAsync(h, s, captures));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task HoldsThatCannotBePlaced_SayWhy(Exception error, string expected)
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        s.Placement.GetStatusAsync(default, default).ThrowsAsyncForAnyArgs(error);
        await s.SeedWallAsync();
        var view = await s.PrepareAsync();

        await s.Service.ApplyAsync(view.Id);
        await s.RunQueuedAsync();

        var place = (await s.CurrentAsync()).Steps.Single(step => step.Key == RefreshTimeline.Place);
        Assert.Equal(RefreshStepState.Failed, place.State);
        Assert.Equal($"Could not place the holds: {expected}", place.Detail);
    }

    private static ImageRecognitionUnavailableException Unavailable(string message) => new(message);

    private static IWallCaptureService Captures()
    {
        var captures = Substitute.For<IWallCaptureService>();
        captures.IsComputeConfigured.Returns(true);
        captures.IsSplatConfigured.Returns(true);
        captures.IsMarkerlessAvailableAsync().ReturnsForAnyArgs(true);
        captures.StartAsync(default, default, default).ReturnsForAnyArgs([]);
        return captures;
    }

    // The step alone: the panel update around it needs the real capture service.
    private static async Task<string?> CaptureStepAsync(WallTestHarness h, RefreshScenario s, IWallCaptureService captures)
    {
        await using var db = h.CreateContext();
        var refresh = await db.WallRefreshes.AsNoTracking().SingleAsync();
        var actors = await s.ActorsForAsync(h.Owner.Id) with { Capture = captures };
        var step = typeof(WallRefreshProcessor).GetMethod("StartCaptureAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await (Task)step.Invoke(s.Processor, [refresh, actors, Guid.NewGuid(), CancellationToken.None])!;
        return RefreshTimeline.Steps(await db.WallRefreshes.AsNoTracking().SingleAsync()).Single(x => x.Key == RefreshTimeline.Capture).Detail;
    }
}
