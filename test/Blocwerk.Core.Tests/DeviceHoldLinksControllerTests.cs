// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>POST</c>, <c>DELETE /api/v1/walls/{w}/hold-links</c> and <c>PUT …/hold-links/finalized</c>: the web's link tool and
/// reminder through the panel service, for the hold editors only, answering the wall's links as the editor reads them.
/// </summary>
public sealed class DeviceHoldLinksControllerTests
{
    [Fact]
    public async Task AModerator_LinksTwoPanelsHolds_AndBreaksTheLink()
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h);
        h.ActingUser = await h.AddMemberAsync("mod@test", WallRole.Moderator);

        var linked = Answer(await Controller(h).Link(h.WallId, new(a, b), default));
        Assert.Equal((2, 1, false), (linked.PanelCount, linked.LinkCount, linked.LinksFinalized));
        Assert.Single(linked.Pairs);

        // The same pair again, either order, changes nothing.
        Assert.Equal(1, Answer(await Controller(h).Link(h.WallId, new(b, a), default)).LinkCount);

        var broken = Answer(await Controller(h).Unlink(h.WallId, b, a, default));
        Assert.Equal(0, broken.LinkCount);
        Assert.Empty(broken.Pairs);
        Assert.Equal(0, Answer(await Controller(h).Unlink(h.WallId, a, b, default)).LinkCount);
    }

    [Fact]
    public async Task APairThatCannotBeLinked_Is400_AndASecondLinkToTheSamePhoto_Is409()
    {
        using var h = new WallTestHarness();
        var (a, b, secondOnA) = await SeedAsync(h);

        Assert.Equal(StatusCodes.Status400BadRequest, Status(await Controller(h).Link(h.WallId, new(a, a), default)));
        Assert.Equal(StatusCodes.Status400BadRequest, Status(await Controller(h).Link(h.WallId, new(a, secondOnA), default)));
        Assert.Equal(StatusCodes.Status400BadRequest, Status(await Controller(h).Link(h.WallId, new(a, Guid.NewGuid()), default)));
        Assert.Equal(StatusCodes.Status400BadRequest, Status(await Controller(h).Link(h.WallId, new(Guid.Empty, b), default)));
        Assert.Equal(StatusCodes.Status400BadRequest, Status(await Controller(h).Link(h.WallId, null, default)));

        Answer(await Controller(h).Link(h.WallId, new(a, b), default));
        var clash = Assert.IsType<ConflictObjectResult>(await Controller(h).Link(h.WallId, new(secondOnA, b), default));
        Assert.Equal(WallPanelService.LinkClashMessage, Assert.IsType<ApiErrorResponse>(clash.Value).Message);
    }

    [Fact]
    public async Task Finalize_HidesTheReminder_AndFalseShowsItAgain()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h);

        Assert.True(Answer(await Controller(h).SetFinalized(h.WallId, new(true), default)).LinksFinalized);
        Assert.True(Answer(await Controller(h).SetFinalized(h.WallId, new(true), default)).LinksFinalized);
        Assert.False(Answer(await Controller(h).SetFinalized(h.WallId, new(false), default)).LinksFinalized);
        Assert.Equal(StatusCodes.Status400BadRequest, Status(await Controller(h).SetFinalized(h.WallId, new(null), default)));
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWhoMayNotEditHolds_Gets403_AndNothingChanges(WallRole role)
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h);
        h.ActingUser = await h.AddMemberAsync("member@test", role);

        var refused = Assert.IsType<ObjectResult>(await Controller(h).Link(h.WallId, new(a, b), default));
        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        Assert.Equal(DeviceHoldLinksController.EditorsOnly, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
        Assert.Equal(StatusCodes.Status403Forbidden, Status(await Controller(h).Unlink(h.WallId, a, b, default)));
        Assert.Equal(StatusCodes.Status403Forbidden, Status(await Controller(h).SetFinalized(h.WallId, new(true), default)));

        await using var db = h.CreateContext();
        Assert.Equal(0, await db.HoldLinks.CountAsync());
        Assert.Null((await db.Walls.SingleAsync(w => w.Id == h.WallId)).LinksFinalizedGeneration);
    }

    [Fact]
    public async Task AnOutsider_AndAnUnknownWall_Get404()
    {
        using var h = new WallTestHarness();
        var (a, b, _) = await SeedAsync(h);
        h.ActingUser = await MeProfileControllerTests.AddUserAsync(h, "outsider@test");

        Assert.IsType<NotFoundResult>(await Controller(h).Link(h.WallId, new(a, b), default));
        Assert.IsType<NotFoundResult>(await Controller(h).Unlink(h.WallId, a, b, default));
        Assert.IsType<NotFoundResult>(await Controller(h).SetFinalized(h.WallId, new(true), default));

        h.ActingUser = h.Owner;
        Assert.IsType<NotFoundResult>(await Controller(h).Link(Guid.NewGuid(), new(a, b), default));
    }

    /// <summary>The wall with two live panels at (0,0) and (1,0): a hold on each, and a second hold on the first.</summary>
    internal static async Task<(Guid A, Guid B, Guid SecondOnA)> SeedAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();
        var left = Panel(h.WallId, 0);
        var right = Panel(h.WallId, 1);
        db.WallPanels.AddRange(left, right);
        var a = Hold(h.WallId, left.Id, 0.2);
        var secondOnA = Hold(h.WallId, left.Id, 0.4);
        var b = Hold(h.WallId, right.Id, 0.6);
        db.Holds.AddRange(a, secondOnA, b);
        await db.SaveChangesAsync();
        return (a.Id, b.Id, secondOnA.Id);
    }

    internal static DeviceHoldLinksController Controller(WallTestHarness h) =>
        new(
            new WallPanelService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance),
            new LinkedHoldWinnerService(h.DbContextFactory, h.CurrentUser, NullLogger<LinkedHoldWinnerService>.Instance),
            h.DbContextFactory,
            h.CurrentUser,
            NullLogger<DeviceHoldLinksController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };

    internal static int? Status(IActionResult result) => Assert.IsAssignableFrom<IStatusCodeActionResult>(result).StatusCode;

    private static WallHoldLinksResponse Answer(IActionResult result) =>
        Assert.IsType<WallHoldLinksResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static WallPanel Panel(Guid wallId, int col) =>
        new() { WallId = wallId, Col = col, Row = 0, Photo = [1, 2, 3], PhotoContentType = "image/jpeg", Generation = 0 };

    private static Hold Hold(Guid wallId, Guid panelId, double x) =>
        new() { WallId = wallId, WallPanelId = panelId, X = x, Y = x, Radius = 0.02, Generation = 0 };
}
