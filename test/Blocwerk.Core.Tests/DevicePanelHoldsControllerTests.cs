// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/panels/{p}/holds</c>: the per-panel hold editor for the companion app. The hold editors (owner,
/// admins, moderators) read the panel's holds and save a batch in the web's order (added, updated, marked changed,
/// deleted); members and guests get 403, other accounts 404, and a batch naming a hold of another panel 400 before
/// anything is written.
/// </summary>
public sealed class DevicePanelHoldsControllerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    public async Task TheHoldEditors_ReadAndSaveABatch_AsTheWebEditorDoes(WallRole? role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        if (role is { } r)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{r}@test", r);
        }

        var api = Controller(f);
        Assert.Equal(new[] { f.Centre.Id, f.Edge.Id }.Order(), Ok(await api.List(f.Harness.WallId, f.PanelId, default)).Select(h => h.Id).Order());

        var clientId = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = clientId, X = 0.2, Y = 0.2, Radius = 0.02, Color = "blue", Category = HoldCategory.Foot }],
            Updated =
            [
                new DevicePanelHoldUpdate
                {
                    Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03, Color = "red", Category = HoldCategory.Hand, StackedOnHoldId = clientId,
                },
            ],
            MarkedChanged = [f.Centre.Id],
            Deleted = [f.Edge.Id],
        };
        var saved = Ok(await api.Save(f.Harness.WallId, f.PanelId, batch, default));

        var added = saved.SavedIds[clientId];
        Assert.Equal(["Edge Problem"], saved.Retired.Select(b => b.Name));
        Assert.Equal(new[] { added, f.Centre.Id }.Order(), saved.Holds.Select(h => h.Id).Order());
        var centre = saved.Holds.Single(h => h.Id == f.Centre.Id);
        Assert.Equal((0.55, "red", added), (centre.X, centre.Color, centre.StackedOnHoldId));
        var fresh = saved.Holds.Single(h => h.Id == added);
        Assert.Equal(("Foot", "blue"), (fresh.Category, fresh.Color));
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWhoIsNoEditor_Gets403_AndNothingChanges(WallRole role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{role}@test", role);

        Refused((await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Result, 403, DevicePanelHoldsController.EditorsOnly);
        Refused((await Controller(f).Save(f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest { Deleted = [f.Edge.Id] }, default)).Result, 403);
        await using var db = f.Harness.CreateContext();
        Assert.NotNull(await db.Holds.FindAsync(f.Edge.Id));
    }

    [Fact]
    public async Task AnotherAccount_AndAnUnknownWall_Get404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var unknown = await Controller(f).List(Guid.NewGuid(), f.PanelId, default);
        f.Harness.ActingUser = await OutsiderAsync(f.Harness);

        Assert.IsType<NotFoundResult>(unknown.Result);
        Assert.IsType<NotFoundResult>((await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Result);
        Assert.IsType<NotFoundResult>((await Controller(f).Save(f.Harness.WallId, f.PanelId, new DevicePanelHoldBatchRequest(), default)).Result);
    }

    [Fact]
    public async Task ABatchNamingAHoldOfAnotherPanel_Is400_BeforeAnythingIsWritten()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = Guid.NewGuid(), X = 0.2, Y = 0.2, Radius = 0.02 }],
            Deleted = [Guid.NewGuid()],
        };

        Refused((await Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default)).Result, 400, DevicePanelHoldsController.UnknownHold);
        Refused((await Controller(f).Save(f.Harness.WallId, f.PanelId, null, default)).Result, 400);
        Assert.Equal(2, Ok(await Controller(f).List(f.Harness.WallId, f.PanelId, default)).Count);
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

    private static DevicePanelHoldsController Controller(PanelCropFixture f)
    {
        var h = f.Harness;
        var panels = new WallPanelService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);
        return new DevicePanelHoldsController(panels, h.WallService, h.DbContextFactory, h.CurrentUser)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
    }
}
