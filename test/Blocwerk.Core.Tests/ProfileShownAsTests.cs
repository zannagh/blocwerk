// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The app's field for each place, beside the switch that older apps know.</summary>
public sealed class ProfileShownAsTests
{
    [Fact]
    public async Task TheAnswers_AreReadAndWritten_AndTheSwitchFollows()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        Assert.Equal(("madeUp", "madeUp"), Answers(await Controller(h).Get()));

        Assert.Equal(("nothing", "madeUp"), Answers(await PatchAsync(h, """{ "shownOnPublicWalls": "nothing" }""")));
        var both = await PatchAsync(h, """{ "shownOnPublicWalls": "madeUp", "shownInGyms": "name" }""");
        Assert.Equal(("madeUp", "name"), Answers(both));
        Assert.Equal((false, true), (Body(both).SharesInfoOnPublicWalls, Body(both).SharesInfoInGyms));

        // Switched off by an app that knows only the switch: the name was shown, so what holds is "nothing".
        Assert.Equal(("madeUp", "nothing"), Answers(await PatchAsync(h, """{ "sharesInfoInGyms": false }""")));
    }

    [Theory]
    [InlineData("""{ "displayName": "New", "shownOnPublicWalls": "Nothing" }""")]
    [InlineData("""{ "displayName": "New", "shownOnPublicWalls": 0 }""")]
    [InlineData("""{ "displayName": "New", "shownInGyms": null }""")]
    [InlineData("""{ "displayName": "New", "shownInGyms": "name", "sharesInfoInGyms": true }""")]
    [InlineData("""{ "displayName": "New", "shownOnPublicWalls": "madeUp", "sharesInfoOnPublicWalls": false }""")]
    [InlineData("""{ "displayName": "New", "homeWallId": null, "shownOnPublicWalls": "madeUp" }""")]
    [InlineData("""{ "displayName": "New", "homeWallId": null, "shownInGyms": "madeUp" }""")]
    public async Task ARefusedAnswer_ChangesNothing(string body)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == h.Owner.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.HomeWallId, h.WallId).SetProperty(u => u.SharedInfoBefore, true).SetProperty(u => u.SharedInfoInGymsBefore, true));
        }

        Assert.IsType<BadRequestObjectResult>(await PatchAsync(h, body));

        await using var after = h.CreateContext();
        var user = await after.Users.SingleAsync(u => u.Id == h.Owner.Id);
        Assert.Equal((null, h.WallId), (user.CustomDisplayName, user.HomeWallId));
        Assert.False(user.SharesInfoInGyms || user.SharesInfoOnPublicWalls || user.HiddenInGyms || user.HiddenOnPublicWalls);
    }

    private static Task<IActionResult> PatchAsync(WallTestHarness h, string body) =>
        Controller(h).Patch(JsonDocument.Parse(body).RootElement.Clone());

    private static (string Walls, string Gyms) Answers(IActionResult result) => (Body(result).ShownOnPublicWalls, Body(result).ShownInGyms);

    private static MeProfileResponse Body(IActionResult result) =>
        Assert.IsType<MeProfileResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static MeProfileController Controller(WallTestHarness h) =>
        new(MeProfileControllerTests.RealCurrentUser(h, h.Owner), MeProfileControllerTests.Apple(h))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
}
