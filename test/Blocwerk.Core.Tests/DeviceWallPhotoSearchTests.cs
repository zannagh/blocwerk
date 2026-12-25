// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Scan;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The app's first wall photo is stored at once; its holds are searched for afterwards.</summary>
public sealed class DeviceWallPhotoSearchTests
{
    [Fact]
    public async Task WithNoWorker_ThePhotoIsKept_AndARetryFindsTheHoldsOnce()
    {
        using var h = new WallTestHarness();
        var wallId = await DeviceWallPhotoControllerTests.EmptyWallAsync(h);
        using var rig = new FirstPhotoRig(h);
        var upload = DeviceWallPhotoControllerTests.Controller(h, PrivacyPhotos.GpsJpeg(), "image/jpeg", rig.Walls);
        Detector(h).Returns(_ => Task.FromException<List<DetectedHold>>(
            new ImageRecognitionUnavailableException(ImageRecognitionUnavailableException.WorkerNotRunningMessage)));

        DeviceWallPhotoControllerTests.Sha(await upload.Upload(wallId, Guid.NewGuid(), [], default));
        await rig.SearchEndedAsync(wallId);

        await AssertPhotoAsync(h, wallId, searchDue: true, holds: 0);
        var standing = Standing(h, rig);
        Assert.Equal(
            new DevicePhotoStanding(InitialPhotoStatus.Unfinished, false, true, true), (await ReadAsync(standing, wallId)).Photo);

        Detector(h).Returns(_ => Task.FromResult(OneHold()));
        Assert.IsType<NoContentResult>(await standing.RetryPhoto(wallId, default));
        await rig.SearchEndedAsync(wallId);

        await AssertPhotoAsync(h, wallId, searchDue: false, holds: 1);
        Assert.Null((await ReadAsync(standing, wallId)).Photo);
    }

    [Fact]
    public async Task TheAnswerDoesNotWait_AndARepeatStartsNoSecondSearch()
    {
        using var h = new WallTestHarness();
        var wallId = await DeviceWallPhotoControllerTests.EmptyWallAsync(h);
        using var rig = new FirstPhotoRig(h);
        var key = Guid.NewGuid();
        var release = new TaskCompletionSource<List<DetectedHold>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = DeviceWallPhotoControllerTests.Controller(h, PrivacyPhotos.GpsJpeg(), "image/jpeg", rig.Walls);
        var repeat = DeviceWallPhotoControllerTests.Controller(h, PrivacyPhotos.GpsJpeg(), "image/jpeg", rig.Walls);
        Detector(h).Returns(_ => release.Task);

        var sha = DeviceWallPhotoControllerTests.Sha(
            await first.Upload(wallId, key, [], default).WaitAsync(TimeSpan.FromSeconds(10)));

        Assert.NotNull(sha);
        await AssertPhotoAsync(h, wallId, searchDue: true, holds: 0);
        Assert.Equal(sha, DeviceWallPhotoControllerTests.Sha(await repeat.Upload(wallId, key, [], default)));

        release.SetResult(OneHold());
        await rig.SearchEndedAsync(wallId);

        await AssertPhotoAsync(h, wallId, searchDue: false, holds: 1);
        await h.HoldDetection.Received(1).DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>());
        await h.ActivityLog.ReceivedWithAnyArgs(1).LogAsync(default, default, default);
        await rig.Push.Received(1).NotifyInitialPhotoReadyAsync(wallId);
    }

    [Fact]
    public async Task AutoDetectFalse_LeavesNoSearchDue_AndStartsNone()
    {
        using var h = new WallTestHarness();
        var wallId = await DeviceWallPhotoControllerTests.EmptyWallAsync(h);
        using var rig = new FirstPhotoRig(h);
        var upload = DeviceWallPhotoControllerTests.Controller(h, PrivacyPhotos.GpsJpeg(), "image/jpeg", rig.Walls);

        DeviceWallPhotoControllerTests.Sha(await upload.Upload(wallId, Guid.NewGuid(), [], default, autoDetect: false));

        await AssertPhotoAsync(h, wallId, searchDue: false, holds: 0);
        Assert.Null(rig.Jobs.Get(wallId));
    }

    private static Task<List<DetectedHold>> Detector(WallTestHarness h) =>
        h.HoldDetection.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>());

    private static List<DetectedHold> OneHold() => [new(0.25, 0.5, 0.03, "red", 0.9)];

    private static async Task AssertPhotoAsync(WallTestHarness h, Guid wallId, bool searchDue, int holds)
    {
        await using var db = h.CreateContext();
        Assert.NotNull(await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.Photo).SingleAsync());
        var panel = await db.WallPanels.IgnoreQueryFilters().SingleAsync(p => p.WallId == wallId);
        Assert.Equal(searchDue ? panel.PhotoRevision : null, panel.PendingDetectionRevision);
        Assert.Equal(holds, await db.Holds.IgnoreQueryFilters().CountAsync(x => x.WallId == wallId && x.WallPanelId == panel.Id));
    }

    private static DeviceWallStandingController Standing(WallTestHarness h, FirstPhotoRig rig) =>
        new(h.DbContextFactory, h.CurrentUser, rig.Walls, new ScanProgressScenario(h).Service(null), rig.Jobs)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };

    private static async Task<DeviceWallStanding> ReadAsync(DeviceWallStandingController api, Guid wallId) =>
        Assert.IsType<DeviceWallStanding>(Assert.IsType<OkObjectResult>(await api.Get(wallId, default)).Value);
}
