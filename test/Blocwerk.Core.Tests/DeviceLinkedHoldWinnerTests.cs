// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary><c>GET</c> and <c>PUT /api/v1/walls/{w}/linked-hold-winner</c>: the wall setting, for wall admins only.</summary>
public sealed class DeviceLinkedHoldWinnerTests
{
    [Fact]
    public async Task AnAdmin_ReadsThePanels_ChoosesOne_AndGoesBackToTheDefault()
    {
        using var h = new WallTestHarness();
        await DeviceHoldLinksControllerTests.SeedAsync(h);
        var controller = DeviceHoldLinksControllerTests.Controller(h);

        var read = Answer(await controller.GetWinner(h.WallId, default));
        Assert.Equal([new DeviceLinkedHoldPanel(0, 0, 1), new DeviceLinkedHoldPanel(1, 0, 2)], read.Panels);
        Assert.Null(read.Chosen);
        Assert.Equal(new DevicePanelCell(0, 0), read.Default);
        Assert.False(read.IsStored);

        var chosen = Answer(await controller.SetWinner(h.WallId, Choose(1, 0), default));
        Assert.Equal(new DevicePanelCell(1, 0), chosen.Chosen);
        Assert.True(chosen.IsStored);

        var reset = Answer(await controller.SetWinner(h.WallId, new() { Panel = null }, default));
        Assert.Null(reset.Chosen);
        Assert.False(reset.IsStored);
    }

    [Fact]
    public async Task ACellWithoutALivePanel_OrNoBody_Is400()
    {
        using var h = new WallTestHarness();
        await DeviceHoldLinksControllerTests.SeedAsync(h);
        var controller = DeviceHoldLinksControllerTests.Controller(h);

        Assert.Equal(StatusCodes.Status400BadRequest, DeviceHoldLinksControllerTests.Status(await controller.SetWinner(h.WallId, Choose(5, 5), default)));
        Assert.Equal(StatusCodes.Status400BadRequest, DeviceHoldLinksControllerTests.Status(await controller.SetWinner(h.WallId, null, default)));

        await using var db = h.CreateContext();
        Assert.Null((await db.Walls.SingleAsync(w => w.Id == h.WallId)).LinkedHoldWinnerCol);
    }

    [Theory]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Member)]
    public async Task ANonAdmin_Gets403_AndAnOutsider404(WallRole role)
    {
        using var h = new WallTestHarness();
        await DeviceHoldLinksControllerTests.SeedAsync(h);
        h.ActingUser = await h.AddMemberAsync("someone@test", role);

        var refused = Assert.IsType<ObjectResult>(await DeviceHoldLinksControllerTests.Controller(h).GetWinner(h.WallId, default));
        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, DeviceHoldLinksControllerTests.Status(
            await DeviceHoldLinksControllerTests.Controller(h).SetWinner(h.WallId, Choose(1, 0), default)));

        h.ActingUser = await MeProfileControllerTests.AddUserAsync(h, "outsider@test");
        Assert.IsType<NotFoundResult>(await DeviceHoldLinksControllerTests.Controller(h).GetWinner(h.WallId, default));
    }

    [Fact]
    public async Task ABodyWithoutPanel_Is400_AndKeepsTheChoice()
    {
        using var h = new WallTestHarness();
        await DeviceHoldLinksControllerTests.SeedAsync(h);
        var controller = DeviceHoldLinksControllerTests.Controller(h);
        await controller.SetWinner(h.WallId, Choose(1, 0), default);

        var refused = Assert.IsType<BadRequestObjectResult>(await controller.SetWinner(h.WallId, new(), default));
        Assert.Equal(DeviceLinkedHoldWinnerRequest.Shape, Assert.IsType<ApiErrorResponse>(refused.Value).Message);

        await using var db = h.CreateContext();
        Assert.Equal(1, (await db.Walls.SingleAsync(w => w.Id == h.WallId)).LinkedHoldWinnerCol);
    }

    [Theory]
    [InlineData("{\"panel\":null}", false)]
    [InlineData("{\"panel\":{\"col\":1,\"row\":0}}", true)]
    public void ABodyWithPanel_Binds_NullIncluded(string json, bool hasCell)
    {
        var body = JsonSerializer.Deserialize<DeviceLinkedHoldWinnerRequest>(json, Web);

        Assert.NotNull(body);
        Assert.True(body.HasPanel);
        Assert.Equal(hasCell, body.Panel is not null);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"panle\":{\"col\":1,\"row\":0}}")]
    public void ABodyWithoutPanel_DoesNotBind(string json) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DeviceLinkedHoldWinnerRequest>(json, Web));

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static DeviceLinkedHoldWinnerRequest Choose(int col, int row) => new() { Panel = new DevicePanelCell(col, row) };

    private static DeviceLinkedHoldWinner Answer(IActionResult result) =>
        Assert.IsType<DeviceLinkedHoldWinner>(Assert.IsType<OkObjectResult>(result).Value);
}
