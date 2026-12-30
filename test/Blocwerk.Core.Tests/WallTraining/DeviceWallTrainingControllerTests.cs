// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>
/// <c>/api/v1/walls/{w}/training</c>: the wall's switch, the offer and making the photos from the app. The rules are the
/// services' (<see cref="TrainingWallConsentTests"/>, <see cref="TrainingWallPhotoTests"/>); here it is what the app is
/// told. That only a linked device key reaches it is held by <see cref="DeviceApiRoutePostureTests"/>.
/// </summary>
public sealed class DeviceWallTrainingControllerTests : IDisposable
{
    private const int Text = TrainingWallStatement.Version;

    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task TheOwner_ReadsTheText_SwitchesOn_MakesThePhotosOnce_AndTakesThemBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync(new Hold { X = 0.3, Y = 0.4, Radius = 0.05, IsAutoDetected = true });

        var off = Answer<DeviceTrainingWall>(await Controller(s).Get(h.WallId, default));
        Assert.Equal((false, true, 0, Text), (off.On, off.CanSwitchOn, off.Photos, off.Text.Version));
        Assert.Equal(TrainingWallStatement.Text, string.Join("\n\n", off.Text.Paragraphs));
        Assert.Null(off.Notice);
        Assert.Equivalent(new { TrainingWallFacts.Used, TrainingWallFacts.NotUsed, TrainingWallFacts.Note }, off.Facts, strict: true);
        Assert.Null(Answer<DeviceTrainingWallOffer>(await Controller(s).Offer(h.WallId, default)).Generation);

        var on = Answer<DeviceTrainingWall>(await Controller(s).SwitchOn(h.WallId, new(off.Text.Version), default));
        Assert.Equal((true, false, 0), (on.On, on.TextChanged, on.Photos));
        Assert.Equal(on.Since, Answer<DeviceTrainingWall>(await Controller(s).SwitchOn(h.WallId, new(Text), default)).Since);

        var offer = Answer<DeviceTrainingWallOffer>(await Controller(s).Offer(h.WallId, default));
        Assert.Equal(TrainingScenario.Generation, offer.Generation);
        Assert.Equal(
            [new DeviceTrainingWallPanel(s.LeftPanel, 0, 0, 1, 1, null), new DeviceTrainingWallPanel(s.RightPanel, 1, 0, 0, 0, null)],
            offer.Panels);

        // The answer was lost and the app asks again.
        var made = Answer<DeviceTrainingWallMade>(await Controller(s).Make(h.WallId, new(offer.Generation), default));
        var again = Answer<DeviceTrainingWallMade>(await Controller(s).Make(h.WallId, new(offer.Generation), default));
        Assert.Equal((2, 0), (made.Made.Count, made.Refused.Count));
        Assert.Empty(again.Made);
        Assert.Equal(made.Made, again.AlreadyThere);

        Assert.Equal(2, Answer<DeviceTrainingWallOff>(await Controller(s).SwitchOff(h.WallId, default)).PhotosTakenBack);
        Assert.Equal(0, Answer<DeviceTrainingWallOff>(await Controller(s).SwitchOff(h.WallId, default)).PhotosTakenBack);
        Assert.False(Answer<DeviceTrainingWall>(await Controller(s).Get(h.WallId, default)).On);
    }

    [Fact]
    public async Task EverybodyButTheOwner_Gets404_AnAdminOfTheWallToo()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.MadeAsync();
        await using (var db = h.CreateContext())
        {
            await db.WallMembers.Where(m => m.UserId == s.Trainer.Id).ExecuteUpdateAsync(u => u.SetProperty(m => m.Role, WallRole.Admin));
        }

        s.ActAs(s.Trainer);
        foreach (var wall in new[] { h.WallId, Guid.NewGuid() })
        {
            Assert.IsType<NotFoundResult>(await Controller(s).Get(wall, default));
            Assert.IsType<NotFoundResult>(await Controller(s).SwitchOn(wall, new(Text), default));
            Assert.IsType<NotFoundResult>(await Controller(s).SwitchOff(wall, default));
            Assert.IsType<NotFoundResult>(await Controller(s).Offer(wall, default));
            Assert.IsType<NotFoundResult>(await Controller(s).Make(wall, new(TrainingScenario.Generation), default));
        }

        // Also without Wall Training of their own: the refusal of the account comes after "not your wall".
        s.ActAs(s.Stranger);
        Assert.IsType<NotFoundResult>(await Controller(s).SwitchOn(h.WallId, new(Text), default));

        s.ActAs(h.Owner);
        Assert.Equal(2, Answer<DeviceTrainingWall>(await Controller(s).Get(h.WallId, default)).Photos);
    }

    [Fact]
    public async Task WhatChangedMeanwhile_Is409_InWordsThatFitTheApp()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();

        Conflict(await Controller(s).Make(h.WallId, new(TrainingScenario.Generation), default), TrainingWallPhotoService.SwitchedOff);
        Conflict(await Controller(s).SwitchOn(h.WallId, new(Text - 1), default), DeviceWallTrainingController.OtherText);

        await s.Consents().SwitchOnAsync(h.WallId, Text);
        Conflict(await Controller(s).Make(h.WallId, new(TrainingScenario.Generation - 1), default), DeviceWallTrainingController.OtherWall);
        using (s.Slots.EnterUser(h.Owner.Id))
        {
            Conflict(await Controller(s).Make(h.WallId, new(TrainingScenario.Generation), default), TrainingUploadSlots.Busy);
        }

        await using var db = h.CreateContext();
        await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(u => u.SetProperty(w => w.LookOverPendingSince, DateTimeOffset.UtcNow));
        Conflict(await Controller(s).Make(h.WallId, new(TrainingScenario.Generation), default), TrainingWallPhotoService.NotFinished);
        Assert.Null(Answer<DeviceTrainingWallOffer>(await Controller(s).Offer(h.WallId, default)).Generation);
        Assert.Empty(await db.TrainingProjects.ToListAsync());
    }

    [Fact]
    public async Task AnUnreadNotice_ComesWithTheSwitch_AndSwitchingOnIs403UntilItIsRead()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await using (var db = h.CreateContext())
        {
            await db.TrainingNoticeReads.ExecuteDeleteAsync();
        }

        Assert.Equal(TrainingNotice.Version, Answer<DeviceTrainingWall>(await Controller(s).Get(h.WallId, default)).Notice?.Version);
        Forbidden(await Controller(s).SwitchOn(h.WallId, new(Text), default), TrainingGate.NoticeUnreadMessage);

        await s.Access().ReadNoticeAsync(TrainingNotice.Version);
        Assert.Null(Answer<DeviceTrainingWall>(await Controller(s).SwitchOn(h.WallId, new(Text), default)).Notice);
    }

    [Fact]
    public async Task AnOwnerSwitchedOffByAnAdministrator_MakesNothing_AndCanStillTakeBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.MadeAsync();
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(h.Owner.Id, false);
        s.ActAs(h.Owner);

        var state = Answer<DeviceTrainingWall>(await Controller(s).Get(h.WallId, default));
        Assert.Equal((true, false, 2), (state.On, state.CanSwitchOn, state.Photos));
        Forbidden(await Controller(s).Make(h.WallId, new(TrainingScenario.Generation), default), TrainingGate.NotEnabledMessage);

        Assert.Equal(2, Answer<DeviceTrainingWallOff>(await Controller(s).SwitchOff(h.WallId, default)).PhotosTakenBack);
        Assert.IsType<NotFoundResult>(await Controller(s).Get(h.WallId, default));
    }

    [Fact]
    public async Task ABodyWithoutItsField_Is400()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();

        Assert.IsType<BadRequestObjectResult>(await Controller(s).SwitchOn(h.WallId, null, default));
        Assert.IsType<BadRequestObjectResult>(await Controller(s).SwitchOn(h.WallId, new(null), default));
        Assert.IsType<BadRequestObjectResult>(await Controller(s).Make(h.WallId, null, default));
        Assert.IsType<BadRequestObjectResult>(await Controller(s).Make(h.WallId, new(null), default));
    }

    [Fact]
    public async Task ThePanelsCrop_SaysThatSavingTakesTheTrainingPhotoBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        Assert.False((await CropAsync(s)).TakesTrainingPhotoBack);

        await s.Consents().SwitchOnAsync(h.WallId, Text);
        await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation);

        Assert.True((await CropAsync(s)).TakesTrainingPhotoBack);
    }

    private async Task<PanelCropState> CropAsync(TrainingScenario s)
    {
        var controller = new DevicePanelCropController(
            new PanelCropService(h.DbContextFactory, h.CurrentUser, NullLogger<PanelCropService>.Instance, trainingFiles: s.Store),
            h.DbContextFactory,
            h.CurrentUser,
            new TrainingPanelNotice(h.DbContextFactory, h.CurrentUser)) { ControllerContext = App() };
        var answer = await controller.Get(h.WallId, s.LeftPanel, default);
        return Assert.IsType<PanelCropState>(Assert.IsType<OkObjectResult>(answer.Result).Value);
    }

    private static T Answer<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Conflict(IActionResult result, string message) =>
        Assert.Equal(message, Assert.IsType<ApiErrorResponse>(Assert.IsType<ConflictObjectResult>(result).Value).Message);

    private static void Forbidden(IActionResult result, string message)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        Assert.Equal(message, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
    }

    private static ControllerContext App() =>
        new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };

    private static DeviceWallTrainingController Controller(TrainingScenario s) =>
        new(s.Access(), s.Consents(), s.WallPhotos(), NullLogger<DeviceWallTrainingController>.Instance) { ControllerContext = App() };
}
