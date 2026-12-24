// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>The app's two routes for starting a wall again: the offer, the refusals with their sentence, and who gets which status.</summary>
public sealed class DeviceStartAgainControllerTests
{
    [Fact]
    public async Task TheOffer_EmptiesTheWall_AndIsGoneThen()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        var api = Controller(h, s);
        Assert.Equal(new ScanStartAgain(s.Scan.ScanId, 2, 22, 17), await OfferAsync(api, s));

        Refused(await api.Post(s.WallId, new StartAgainRequest(null), default), 400);
        Refused(await api.Post(s.WallId, new StartAgainRequest(Guid.NewGuid()), default), 409);
        Assert.Equal(22, (await s.LiveHoldsAsync()).Count);

        Assert.IsType<NoContentResult>(await api.Post(s.WallId, new StartAgainRequest(s.Scan.ScanId), default));
        Assert.Empty(await s.LiveHoldsAsync());
        Assert.Null(await OfferAsync(api, s));
        Assert.Equal(WallScanProcessService.StartAgainRefusal, Refused(await api.Post(s.WallId, new StartAgainRequest(s.Scan.ScanId), default), 409));
    }

    [Fact]
    public async Task ABoulderSetSince_IsA409WithTheReason_AndTheOfferIsGone()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Boulders.Add(new Boulder { WallId = s.WallId, Name = "First", CreatedByUserId = h.Owner.Id, Generation = 1 });
            await db.SaveChangesAsync();
        }

        var api = Controller(h, s);
        Assert.Null(await OfferAsync(api, s));
        Assert.Equal(StartAgainStops.Boulder, Refused(await api.Post(s.WallId, new StartAgainRequest(s.Scan.ScanId), default), 409));
        Assert.Equal(22, (await s.LiveHoldsAsync()).Count);
    }

    [Fact]
    public async Task AMember_Gets403_AndAnOutsider404()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        var member = await AccessRequestKit.StrangerAsync(h, "member");
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = s.WallId, UserId = member.Id, Role = WallRole.Member });
            await db.SaveChangesAsync();
        }

        h.ActingUser = member;
        Refused(await Controller(h, s).Get(s.WallId, default), 403);
        Refused(await Controller(h, s).Post(s.WallId, new StartAgainRequest(s.Scan.ScanId), default), 403);
        h.ActingUser = await AccessRequestKit.StrangerAsync(h, "outsider");
        Assert.IsType<NotFoundResult>(await Controller(h, s).Get(s.WallId, default));
        Assert.IsType<NotFoundResult>(await Controller(h, s).Post(s.WallId, new StartAgainRequest(s.Scan.ScanId), default));
        Assert.Equal(22, (await s.LiveHoldsAsync()).Count);
    }

    private static DeviceStartAgainController Controller(WallTestHarness h, FirstScanScenario s) =>
        new(h.DbContextFactory, h.CurrentUser, s.Scan.Service);

    private static async Task<ScanStartAgain?> OfferAsync(DeviceStartAgainController api, FirstScanScenario s) =>
        Assert.IsType<StartAgainResponse>(Assert.IsType<OkObjectResult>(await api.Get(s.WallId, default)).Value).Offer;

    private static string Refused(IActionResult result, int status)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        return Assert.IsType<ApiErrorResponse>(refused.Value).Message;
    }
}
