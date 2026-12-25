// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Scan;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/standing</c> for the companion app: the wall page's lines about the first photo and the 3D scan, with
/// the page's access, and the retry of the hold search. Who may call at all is <see cref="DeviceApiRoutePostureTests"/>.
/// </summary>
public sealed class DeviceWallStandingControllerTests
{
    private readonly IWallService walls = Substitute.For<IWallService>();

    [Fact]
    public async Task ARunningSearch_ThenAFailedOne_ThenTheRetry()
    {
        using var h = new WallTestHarness();
        await SeedPendingAsync(h);
        using var searches = new HoldSearchJobs();
        var fail = new TaskCompletionSource<HoldProposalRunResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        searches.TryStart(h.WallId, (_, _) => fail.Task, out _, initialPhoto: true);
        var api = Controller(h, searches);

        Assert.Equal(new DevicePhotoStanding(InitialPhotoStatus.Finding, true, false, false), (await ReadAsync(api, h)).Photo);

        fail.SetException(new InvalidOperationException("broke"));
        await WaitForFailureAsync(searches, h.WallId);
        Assert.Equal(new DevicePhotoStanding(InitialPhotoStatus.Unfinished, false, true, true), (await ReadAsync(api, h)).Photo);

        var again = new TaskCompletionSource<HoldProposalRunResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        walls.When(w => w.RetryInitialDetectionAsync(h.WallId)).Do(_ => searches.TryStart(h.WallId, (_, _) => again.Task, out var _, initialPhoto: true));
        Assert.IsType<NoContentResult>(await api.RetryPhoto(h.WallId, default));
        Assert.Equal(new DevicePhotoStanding(InitialPhotoStatus.Finding, true, false, false), (await ReadAsync(api, h)).Photo);
    }

    [Fact]
    public async Task WithoutASearchHere_AnAdminMayRetry_AndNothingPendingIsA409()
    {
        using var h = new WallTestHarness();
        await SeedPendingAsync(h);
        using var searches = new HoldSearchJobs();
        var api = Controller(h, searches);

        Assert.Equal(new DevicePhotoStanding(InitialPhotoStatus.Finding, true, false, true), (await ReadAsync(api, h)).Photo);

        await using (var db = h.CreateContext())
        {
            db.WallPanels.RemoveRange(db.WallPanels);
            await db.SaveChangesAsync();
        }

        Assert.Equal(new DeviceWallStanding(null, null), await ReadAsync(api, h));
        Assert.Equal(DeviceWallStandingController.NothingPending, Refused(await api.RetryPhoto(h.WallId, default), 409));
        await walls.DidNotReceiveWithAnyArgs().RetryInitialDetectionAsync(default);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    public async Task WithoutTheAdminRole_TheLinesAreRead_WithoutReasonOrButton(WallRole role)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.ProcessingFailed, error: "secret reason");
        using var searches = new HoldSearchJobs();
        await s.ActAsAsync(role);
        var api = Controller(h, searches, s);

        Assert.Equal(
            new DeviceScanStanding(s.ScanId, "Failed", "The 3D scan of this wall could not be used yet.", false, true, false, null, false, false, false, false),
            (await ReadAsync(api, h)).Scan);

        // A photo on the wall ends its first setup: the scan's line is the admins' from then on.
        await AddPendingAsync(h);
        var standing = await ReadAsync(api, h);
        Assert.False(standing.Photo!.CanRetry);
        Assert.Null(standing.Scan);
        Refused(await api.RetryPhoto(h.WallId, default), 403);
        await walls.DidNotReceiveWithAnyArgs().RetryInitialDetectionAsync(default);
    }

    [Theory]
    [InlineData(WallCaptureStatus.ProcessingFailed, "The 3D scan of this wall could not be used yet: it broke.", "Retry", false)]
    [InlineData(WallCaptureStatus.Received, "The 3D scan of this wall is uploaded and waits to be processed.", "Start processing", false)]
    [InlineData(WallCaptureStatus.ModelProposed, "The wall's 3D model is ready. Check it and confirm it.", null, true)]
    public async Task AnAdmin_ReadsTheScansReasonAndButtons(WallCaptureStatus status, string text, string? start, bool checkModel)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, status, error: "it broke.");
        using var searches = new HoldSearchJobs();

        var scan = (await ReadAsync(Controller(h, searches, s), h)).Scan!;

        Assert.Equal((text, start is not null, start, checkModel), (scan.Text, scan.CanStart, scan.Start, scan.CheckModel));
    }

    [Theory]
    [InlineData(WallCaptureStatus.Received)]
    [InlineData(WallCaptureStatus.ProcessingFailed)]
    public async Task RawFilesGone_TheAppIsToldToScanAgain(WallCaptureStatus status)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, status, error: "it broke. " + RunnerFailureWords.Retry);
        using var scans = new ScanScenario(h);
        s.Files = scans.Files;
        ScanRawFiles.Delete(scans.Storage, s.ScanId, DateTimeOffset.UtcNow);
        using var searches = new HoldSearchJobs();

        var scan = (await ReadAsync(Controller(h, searches, s), h)).Scan!;

        Assert.Equal((false, (string?)null, true), (scan.CanStart, scan.Start, scan.ScanAgain));
        Assert.Equal("The 3D scan of this wall cannot be processed again. " + WallScanProcessService.RawGoneRefusal, scan.Text);
    }

    [Fact]
    public async Task AKiosk_ReadsWithoutButtons_AndMayNotRetry()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.Received);
        using var searches = new HoldSearchJobs();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);
        var api = Controller(h, searches, s, kiosk);

        var scan = (await ReadAsync(api, h)).Scan!;

        Assert.Equal((false, null), (scan.CanStart, scan.Start));
        await AddPendingAsync(h);
        Assert.False((await ReadAsync(api, h)).Photo!.CanRetry);
        Refused(await api.RetryPhoto(h.WallId, default), 403);
        await walls.DidNotReceiveWithAnyArgs().RetryInitialDetectionAsync(default);
    }

    [Fact]
    public async Task AGuest_ReadsNothing_AndAStrangerSeesNoWall()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.Received);
        await AddPendingAsync(h);
        using var searches = new HoldSearchJobs();
        await s.ActAsAsync(WallRole.Guest);
        var api = Controller(h, searches, s);

        Assert.Equal(new DeviceWallStanding(null, null), await ReadAsync(api, h));
        Refused(await api.RetryPhoto(h.WallId, default), 403);

        h.ActingUser = new User { Identifier = "stranger@test", DisplayName = "stranger" };
        Assert.IsType<NotFoundResult>(await api.Get(h.WallId, default));
        Assert.IsType<NotFoundResult>(await api.RetryPhoto(h.WallId, default));
        await walls.DidNotReceiveWithAnyArgs().RetryInitialDetectionAsync(default);
    }

    private static async Task SeedPendingAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        await AddPendingAsync(h);
    }

    private static async Task AddPendingAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        db.WallPanels.Add(new WallPanel { WallId = h.WallId, Generation = 0, Photo = [1], PendingDetectionRevision = 0 });
        await db.SaveChangesAsync();
    }

    private static async Task WaitForFailureAsync(HoldSearchJobs searches, Guid wallId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (searches.Get(wallId)!.State != JobStates.Failed)
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    private static async Task<DeviceWallStanding> ReadAsync(DeviceWallStandingController api, WallTestHarness h) =>
        Assert.IsType<DeviceWallStanding>(Assert.IsType<OkObjectResult>(await api.Get(h.WallId, default)).Value);

    private static string Refused(IActionResult result, int status)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        return Assert.IsType<ApiErrorResponse>(refused.Value).Message;
    }

    private DeviceWallStandingController Controller(
        WallTestHarness h, HoldSearchJobs searches, ScanProgressScenario? s = null, IKioskContext? kiosk = null) =>
        new(h.DbContextFactory, h.CurrentUser, walls, (s ?? new ScanProgressScenario(h)).Service(kiosk), searches, kiosk)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
}
