// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary><c>homeGymId</c> of <c>GET</c>/<c>PATCH /api/v1/me/profile</c>.</summary>
public sealed class GymHomeApiTests
{
    [Fact]
    public async Task Patch_SetsAndClearsTheHomeGym_AndTheAnswerShowsIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, _) = await GymKit.GymAsync(h);

        var set = Body(await PatchAsync(h, $$"""{ "homeGymId": "{{gymId}}", "homeWallId": null }"""));
        Assert.Equal((null, gymId), (set.HomeWallId, set.HomeGymId));
        Assert.Equal(gymId, Body(await MeProfileControllerTests.Controller(h, h.Owner).Get()).HomeGymId);

        var wall = Body(await PatchAsync(h, $$"""{ "homeWallId": "{{h.WallId}}", "homeGymId": null }"""));
        Assert.Equal((h.WallId, null), (wall.HomeWallId, wall.HomeGymId));

        var back = Body(await PatchAsync(h, $$"""{ "homeGymId": "{{gymId}}" }"""));
        Assert.Equal((null, gymId), (back.HomeWallId, back.HomeGymId));

        var cleared = Body(await PatchAsync(h, """{ "homeGymId": null }"""));
        Assert.Equal((null, null), (cleared.HomeWallId, cleared.HomeGymId));
    }

    [Theory]
    [InlineData("""{ "displayName": "Sneaky", "homeWallId": "WALL", "homeGymId": "GYM" }""", "Send either homeWallId or homeGymId, not both.")]
    [InlineData("""{ "displayName": "Sneaky", "homeWallId": null, "homeGymId": "HIDDEN" }""", "homeGymId must be a gym you can see.")]
    [InlineData("""{ "displayName": "Sneaky", "homeGymId": "not-a-guid" }""", "homeGymId must be a gym id or null.")]
    public async Task Patch_ARefusal_ChangesNothing(string body, string message)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, _) = await GymKit.GymAsync(h);
        var (hiddenId, _) = await GymKit.GymAsync(h, "Keller");
        await GymKit.HideAsync(h, hiddenId);
        await MeProfileControllerTests.RealCurrentUser(h, h.Owner).SetHomeWallAsync(h.WallId);

        var result = await PatchAsync(
            h, body.Replace("WALL", h.WallId.ToString()).Replace("GYM\"", gymId + "\"").Replace("HIDDEN", hiddenId.ToString()));

        Assert.Equal(message, Assert.IsType<ApiErrorResponse>(Assert.IsType<BadRequestObjectResult>(result).Value).Message);
        Assert.Equal((h.WallId, null), await GymHomeTests.HomeAsync(h, h.Owner));
        Assert.Null(Body(await MeProfileControllerTests.Controller(h, h.Owner).Get()).CustomDisplayName);
    }

    private static Task<IActionResult> PatchAsync(WallTestHarness h, string body) =>
        MeProfileControllerTests.Controller(h, h.Owner).Patch(JsonDocument.Parse(body).RootElement.Clone());

    private static MeProfileResponse Body(IActionResult result) =>
        Assert.IsType<MeProfileResponse>(Assert.IsType<OkObjectResult>(result).Value);
}
