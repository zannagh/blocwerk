// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>The app's two routes for undoing an update: the offer, the refusals with their sentence, and who gets which status.</summary>
public sealed class DeviceUpdateUndoControllerTests
{
    [Fact]
    public async Task TheOffer_IsUndone_AndNothingIsLeftToUndo()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var preview = await s.PreviewAsync();
        var api = Controller(s);
        var read = await ReadAsync(api, s);
        var offer = read.Offer!;
        Assert.Null(read.Blocked);
        Assert.Equal(
            (preview.RecordId, preview.Version, preview.Until, preview.Panels, "unchanged"),
            (offer.RecordId, offer.Version, offer.Until, offer.Panels, offer.Model));
        Assert.Equal(preview.BouldersKept, offer.BouldersKept);

        Refused(await api.Post(s.WallId, new UndoUpdateRequest(offer.RecordId, null), default), 400);
        Assert.IsType<NoContentResult>(await api.Post(s.WallId, new UndoUpdateRequest(offer.RecordId, offer.Version), default));

        await using var db = s.H.CreateContext();
        Assert.NotNull((await db.WallUpdateRecords.SingleAsync(r => r.Id == offer.RecordId)).UndoneAt);
        Assert.Equal(new UpdateUndoResponse(null, null), await ReadAsync(api, s));
        Refused(await api.Post(s.WallId, new UndoUpdateRequest(offer.RecordId, offer.Version), default), 409);
    }

    [Fact]
    public async Task AWallThatChangedSince_IsA409_AndNothingIsUndone()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var api = Controller(s);
        var offer = (await ReadAsync(api, s)).Offer!;
        await s.AddBoulderAsync("Set since", s.NewHoldId);

        var message = Refused(await api.Post(s.WallId, new UndoUpdateRequest(offer.RecordId, offer.Version), default), 409);

        Assert.Equal(WallUndoGuard.ChangedMessage, message);
        Assert.Contains("Set since", (await ReadAsync(api, s)).Offer!.BouldersKept);
    }

    [Fact]
    public async Task AnotherOpenUpdate_IsSaidInASentence()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.EditAsync(db =>
        {
            db.WallPanels.Add(new WallPanel { WallId = s.WallId, Col = 2, StagedPhoto = [9], StagedPhotoContentType = "image/jpeg", Generation = 4 });
            return Task.CompletedTask;
        });

        Assert.Equal(new UpdateUndoResponse(null, WallUndoGuard.OtherUpdateMessage), await ReadAsync(Controller(s), s));
    }

    [Fact]
    public async Task AMember_Gets403_AndAnOutsider404()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var offer = await s.PreviewAsync();
        var request = new UndoUpdateRequest(offer.RecordId, offer.Version);
        var member = await AccessRequestKit.StrangerAsync(s.H, "member");
        await s.EditAsync(db =>
        {
            db.WallMembers.Add(new WallMember { WallId = s.WallId, UserId = member.Id, Role = WallRole.Member });
            return Task.CompletedTask;
        });

        s.H.ActingUser = member;
        Refused(await Controller(s).Get(s.WallId, default), 403);
        Refused(await Controller(s).Post(s.WallId, request, default), 403);
        s.H.ActingUser = await AccessRequestKit.StrangerAsync(s.H, "outsider");
        Assert.IsType<NotFoundResult>(await Controller(s).Get(s.WallId, default));
        Assert.IsType<NotFoundResult>(await Controller(s).Post(s.WallId, request, default));
    }

    private static DeviceUpdateUndoController Controller(UndoScenario s) => new(s.H.DbContextFactory, s.H.CurrentUser, s.Service());

    private static async Task<UpdateUndoResponse> ReadAsync(DeviceUpdateUndoController api, UndoScenario s) =>
        Assert.IsType<UpdateUndoResponse>(Assert.IsType<OkObjectResult>(await api.Get(s.WallId, default)).Value);

    private static string Refused(IActionResult result, int status)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        return Assert.IsType<ApiErrorResponse>(refused.Value).Message;
    }
}
