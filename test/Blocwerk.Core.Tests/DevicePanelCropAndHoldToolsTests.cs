// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.WallTraining.Walls;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The panel crop (<c>/api/v1/walls/{w}/panels/{p}/crop</c>) and the hold editor's merge and split
/// (<c>/api/v1/walls/{w}/holds/…</c>) for the companion app: the crop is for wall admins, the hold tools for the hold
/// editors (admins and moderators); members and guests get 403, other accounts 404, and a bad body 400.
/// </summary>
public sealed class DevicePanelCropAndHoldToolsTests
{
    [Fact]
    public async Task TheOwner_PreviewsCropsAndUndoes_AndACropThatCutsOffHoldsWaitsForConfirmation()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var crop = Crop(f);
        var keepCentre = new DevicePanelCropRequest { Left = 0.3, Top = 0.3, Width = 0.4, Height = 0.4, PhotoRevision = 0 };

        Assert.False(Ok(await crop.Get(f.Harness.WallId, f.PanelId, default)).IsCropped);
        var preview = Ok(await crop.Preview(f.Harness.WallId, f.PanelId, keepCentre, default));
        Assert.Contains(f.Edge.Id, preview.RemovedHoldIds);

        Assert.False(Ok(await crop.Crop(f.Harness.WallId, f.PanelId, keepCentre, default)).Applied);
        keepCentre.ConfirmRemovals = true;
        var cropped = Ok(await crop.Crop(f.Harness.WallId, f.PanelId, keepCentre, default));
        Assert.True(cropped.Applied);
        Assert.True(Ok(await crop.Get(f.Harness.WallId, f.PanelId, default)).IsCropped);

        // The same rectangle again was drawn on the photo before this crop: stale, refused, nothing written.
        Refused((await crop.Crop(f.Harness.WallId, f.PanelId, keepCentre, default)).Result, 409, DevicePanelCropController.StaleRevision);
        Assert.Equal(cropped.PhotoRevision, Ok(await crop.Get(f.Harness.WallId, f.PanelId, default)).PhotoRevision);

        Assert.True(Ok(await crop.Undo(f.Harness.WallId, f.PanelId, default)).Applied);
        Refused((await crop.Undo(f.Harness.WallId, f.PanelId, default)).Result, 409, "This panel photo is not cropped.");
    }

    [Theory]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task OnlyAdmins_Crop(WallRole role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{role}@test", role);
        var body = new DevicePanelCropRequest { Left = 0.1, Top = 0.1, Width = 0.8, Height = 0.8, ConfirmRemovals = true, PhotoRevision = 0 };

        Refused((await Crop(f).Get(f.Harness.WallId, f.PanelId, default)).Result, 403);
        Refused((await Crop(f).Crop(f.Harness.WallId, f.PanelId, body, default)).Result, 403);
        Assert.False((await f.Service.GetStateAsync(f.Harness.WallId, f.PanelId))!.IsCropped);
    }

    [Fact]
    public async Task TheCrop_Answers404ToAnotherAccount_AndToAnUnknownPanel_And400ToABadRectangle()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();

        Refused((await Crop(f).Get(f.Harness.WallId, Guid.NewGuid(), default)).Result, 404, DevicePanelCropController.PanelNotFound);
        Refused((await Crop(f).Preview(f.Harness.WallId, f.PanelId, new DevicePanelCropRequest { Left = 0.1 }, default)).Result, 400);
        Refused(
            (await Crop(f).Preview(f.Harness.WallId, f.PanelId, new DevicePanelCropRequest { Left = 0.9, Top = 0, Width = 0.5, Height = 1 }, default)).Result,
            400,
            DevicePanelCropController.BadRectangle);
        Refused(
            (await Crop(f).Crop(f.Harness.WallId, f.PanelId, new DevicePanelCropRequest { Left = 0.1, Top = 0.1, Width = 0.8, Height = 0.8 }, default)).Result,
            400,
            DevicePanelCropRequest.CropShape);
        Refused(
            (await Crop(f).Crop(f.Harness.WallId, Guid.NewGuid(), new DevicePanelCropRequest { Left = 0.1, Top = 0.1, Width = 0.8, Height = 0.8, PhotoRevision = 0 }, default)).Result,
            404,
            DevicePanelCropController.PanelNotFound);
        f.Harness.ActingUser = await OutsiderAsync(f.Harness);
        Assert.IsType<NotFoundResult>((await Crop(f).Get(f.Harness.WallId, f.PanelId, default)).Result);
    }

    [Fact]
    public async Task AnUnreadablePhoto_IsA409_AndTheServicesOtherFailuresAre4xx_WithFixedMessages()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallPanels.Where(p => p.Id == f.PanelId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Photo, new byte[] { 1, 2, 3 }));
        }

        var body = new DevicePanelCropRequest { Left = 0.1, Top = 0.1, Width = 0.8, Height = 0.8, PhotoRevision = 0, ConfirmRemovals = true };
        Refused((await Crop(f).Preview(f.Harness.WallId, f.PanelId, body, default)).Result, 409, DevicePanelCropController.Unreadable);
        Refused((await Crop(f).Crop(f.Harness.WallId, f.PanelId, body, default)).Result, 409, DevicePanelCropController.Unreadable);
        Assert.Equal(
            (StatusCodes.Status400BadRequest, DevicePanelCropController.BadRectangle),
            DevicePanelCropController.Refusals["The crop rectangle does not fit the photo."]);
        Assert.All(DevicePanelCropController.Refusals.Values, r => Assert.InRange(r.Status, 400, 499));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Moderator)]
    public async Task TheHoldEditors_MergeAndUndo(WallRole? role)
    {
        using var h = new WallTestHarness();
        var s = await HoldDuplicateScenario.CreateAsync(h);
        var first = await s.AddHoldAsync(0.30, 0.30, 0.03, auto: true);
        var second = await s.AddHoldAsync(0.33, 0.30, 0.03, auto: true);
        if (role is { } r)
        {
            h.ActingUser = await h.AddMemberAsync($"{r}@test", r);
        }

        var tools = Tools(h, s.MergeSplit());
        var preview = Ok(await tools.PreviewMerge(h.WallId, new DeviceHoldPairRequest { FirstId = first, SecondId = second }, default));
        Assert.Contains(preview.SuggestedKeptId, new[] { first, second });

        var merged = Ok(await tools.Merge(h.WallId, new DeviceHoldPairRequest { FirstId = first, SecondId = second }, default));
        Assert.Equal(first, merged.KeptHoldId);
        Assert.DoesNotContain(second, (await s.HoldsAsync()).Keys);

        Ok(await tools.Undo(h.WallId, merged.BatchId, default));
        Assert.Contains(second, (await s.HoldsAsync()).Keys);
    }

    [Fact]
    public async Task ASplitPreview_SaysWhyACutMisses()
    {
        using var h = new WallTestHarness();
        var s = await HoldDuplicateScenario.CreateAsync(h);
        var hold = await s.AddHoldAsync(0.30, 0.30, 0.03, auto: true);
        var missing = new DeviceHoldSplitRequest { Stroke = [new NormalizedPoint(0.8, 0.8), new NormalizedPoint(0.9, 0.9)] };

        Assert.NotNull(Ok(await Tools(h, s.MergeSplit()).PreviewSplit(h.WallId, hold, missing, default)).Refusal);
        Refused((await Tools(h, s.MergeSplit()).Split(h.WallId, hold, missing, default)).Result, 400);
        Refused((await Tools(h, s.MergeSplit()).Split(h.WallId, hold, new DeviceHoldSplitRequest(), default)).Result, 400, DeviceHoldSplitRequest.StrokeShape);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWhoIsNoEditor_Gets403_AndNothingIsMerged(WallRole role)
    {
        using var h = new WallTestHarness();
        var s = await HoldDuplicateScenario.CreateAsync(h);
        var first = await s.AddHoldAsync(0.30, 0.30, 0.03, auto: true);
        var second = await s.AddHoldAsync(0.33, 0.30, 0.03, auto: true);
        h.ActingUser = await h.AddMemberAsync($"{role}@test", role);

        Refused((await Tools(h, s.MergeSplit()).Merge(h.WallId, new DeviceHoldPairRequest { FirstId = first, SecondId = second }, default)).Result, 403, DeviceHoldToolsController.EditorsOnly);
        Assert.Contains(second, (await s.HoldsAsync()).Keys);
    }

    [Fact]
    public async Task TheHoldTools_Answer404ToAnotherAccount_And400ToAMissingHold()
    {
        using var h = new WallTestHarness();
        var s = await HoldDuplicateScenario.CreateAsync(h);
        var first = await s.AddHoldAsync(0.30, 0.30, 0.03, auto: true);

        Refused((await Tools(h, s.MergeSplit()).Merge(h.WallId, new DeviceHoldPairRequest { FirstId = first }, default)).Result, 400);
        Refused((await Tools(h, s.MergeSplit()).Merge(h.WallId, new DeviceHoldPairRequest { FirstId = first, SecondId = Guid.NewGuid() }, default)).Result, 400);
        h.ActingUser = await OutsiderAsync(h);
        Assert.IsType<NotFoundResult>((await Tools(h, s.MergeSplit()).Merge(h.WallId, new DeviceHoldPairRequest { FirstId = first, SecondId = first }, default)).Result);
    }

    private static T Ok<T>(ActionResult<T> result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static void Refused(IActionResult? result, int status, string? message = null)
    {
        var refused = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static DevicePanelCropController Crop(PanelCropFixture f) =>
        new(f.Service, f.Harness.DbContextFactory, f.Harness.CurrentUser, new TrainingPanelNotice(f.Harness.DbContextFactory, f.Harness.CurrentUser)) { ControllerContext = DeviceContext() };

    private static DeviceHoldToolsController Tools(WallTestHarness h, IHoldMergeSplitService service) =>
        new(service, h.DbContextFactory, h.CurrentUser) { ControllerContext = DeviceContext() };

    private static ControllerContext DeviceContext() =>
        new() { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };
}
