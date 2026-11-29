// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/boulders/{b}/revise-prefill</c>: the revise page's pre-selection, with the right to revise
/// (creator, setter, wall admin); another member gets 403, an outsider 404.
/// </summary>
public sealed class DeviceRevisePrefillControllerTests
{
    [Fact]
    public async Task TheCreator_GetsTheHoldsCarriedOntoTodaysWall_AndOthersAreRefused()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync();
        var boulder = await h.BoulderService.CreateBoulderAsync(
            h.WallId, "B", "6A", [new BoulderHoldInput(holds[0].Id, HoldType.Start), new BoulderHoldInput(holds[1].Id)]);

        var prefill = Prefill(await Controller(h).Get(h.WallId, boulder.Id, h.WallService, Panels(), default));
        Assert.Equal(
            new[] { holds[0].Id, holds[1].Id }.Order(),
            prefill.Holds.Select(p => p.HoldId).Order());
        Assert.Contains(prefill.Holds, p => p.HoldId == holds[0].Id && p.Type == "Start" && !p.Guessed);
        Assert.Equal((0, 0), (prefill.UnmappedCount, prefill.SplitCount));

        Assert.IsType<NotFoundResult>(await Controller(h).Get(Guid.NewGuid(), boulder.Id, h.WallService, Panels(), default));
        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);
        var refused = Assert.IsType<ObjectResult>(await Controller(h).Get(h.WallId, boulder.Id, h.WallService, Panels(), default));
        Assert.Equal(403, refused.StatusCode);

        await using (var db = h.CreateContext())
        {
            var outsider = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
            db.Users.Add(outsider);
            await db.SaveChangesAsync();
            h.ActingUser = outsider;
        }

        Assert.IsType<NotFoundResult>(await Controller(h).Get(h.WallId, boulder.Id, h.WallService, Panels(), default));
    }

    private static IWallPanelService Panels()
    {
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelsAsync(Arg.Any<Guid>()).Returns(Task.FromResult<IReadOnlyList<WallPanelInfo>>([]));
        return panels;
    }

    private static DeviceRevisePrefill Prefill(IActionResult result) =>
        Assert.IsType<DeviceRevisePrefill>(Assert.IsType<OkObjectResult>(result).Value);

    private static DeviceRevisePrefillController Controller(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, h.BoulderService)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
