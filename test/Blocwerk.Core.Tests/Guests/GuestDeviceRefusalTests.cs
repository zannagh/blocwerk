// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>
/// A service's own guest refusal on the device routes is a 403, never the 401 that makes the app sign the person out or
/// keep the write queued.
/// </summary>
public sealed class GuestDeviceRefusalTests
{
    [Fact]
    public async Task ABoulderRevise_RefusedByTheService_Is403()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        var boulders = Substitute.For<IBoulderService>();
        boulders.GetBoulderAsync(s.BoulderId).Returns(new Boulder { Id = s.BoulderId, WallId = h.WallId, Name = "B" });
        boulders.ReviseBoulderAsync(default, default, default!).ThrowsAsyncForAnyArgs(new GuestReadOnlyException());
        h.ActingUser = s.Guest;
        var controller = new DeviceBouldersController(boulders, h.CurrentUser, Receipts(h), h.WallHoldTypes) { ControllerContext = Context() };

        var answer = await controller.Revise(h.WallId, s.BoulderId, new DeviceReviseBoulderRequest { ClientRequestId = Guid.NewGuid() });

        AssertForbidden(answer);
    }

    [Fact]
    public async Task ABetaDeleteAndUpload_RefusedByTheService_Are403()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        var boulders = Substitute.For<IBoulderService>();
        boulders.GetBoulderAsync(s.BoulderId).Returns(new Boulder { Id = s.BoulderId, WallId = h.WallId, Name = "B" });
        var clip = new BetaVideoInfo(
            Guid.NewGuid(), s.BoulderId, s.Guest.Id, "Guest", DateTimeOffset.UtcNow, "video/mp4", 1, false, false,
            BetaVideoEncodingStatus.Pending);
        var videos = Substitute.For<IBetaVideoService>();
        videos.GetVideosAsync(s.BoulderId).Returns([clip]);
        videos.DeleteVideoAsync(clip.Id).ThrowsAsync(new GuestReadOnlyException());
        videos.EnsureCanUploadAsync(s.BoulderId).ThrowsAsync(new GuestReadOnlyException());
        h.ActingUser = s.Guest;
        var context = Context();
        context.HttpContext.Request.ContentLength = 10;
        var controller = new DeviceBetaVideosController(boulders, videos, h.CurrentUser, Receipts(h)) { ControllerContext = context };
        var settings = new BlocwerkSettings();

        AssertForbidden(await controller.Delete(h.WallId, s.BoulderId, clip.Id, null));
        AssertForbidden(await controller.Upload(
            h.WallId, s.BoulderId, null, h.BetaStorage, new BetaVideoQuota(h.DbContextFactory, h.CurrentUser, settings), settings,
            NullLoggerFactory.Instance, CancellationToken.None));
    }

    private static DeviceWriteReceiptService Receipts(WallTestHarness h) => new(h.DbContextFactory);

    private static ControllerContext Context() => new() { HttpContext = new DefaultHttpContext() };

    private static void AssertForbidden(IActionResult answer) =>
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsAssignableFrom<ObjectResult>(answer).StatusCode);
}
