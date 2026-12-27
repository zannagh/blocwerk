// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The app's routes for a gym's star and the filter left on its map: the caller's own, and nobody else's.</summary>
public sealed class DeviceGymPreferencesControllerTests
{
    [Fact]
    public async Task AStar_ShowsInTheGymAndTheList_ForTheCallerOnly()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var other = await GymKit.AccountAsync(h, "other");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");

        Assert.Equal(200, Status(await Prefs(h, me).SetFavourite(gymId, new DeviceGymFavouriteRequest(true), default)));

        Assert.True(await IsFavouriteAsync(h, me, gymId));
        Assert.False(await IsFavouriteAsync(h, other, gymId));
        Assert.True(await ListedAsFavouriteAsync(h, me, gymId));
        Assert.False(await ListedAsFavouriteAsync(h, other, gymId));

        await Prefs(h, me).SetFavourite(gymId, new DeviceGymFavouriteRequest(false), default);
        Assert.False(await IsFavouriteAsync(h, me, gymId));
    }

    [Fact]
    public async Task AStarWithoutAnswer_Or_ForAGymNotThere_IsRefused()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");

        Assert.Equal(400, Status(await Prefs(h, me).SetFavourite(Guid.NewGuid(), new DeviceGymFavouriteRequest(null), default)));
        Assert.Equal(400, Status(await Prefs(h, me).SetFavourite(Guid.NewGuid(), null, default)));
        Assert.Equal(404, Status(await Prefs(h, me).SetFavourite(Guid.NewGuid(), new DeviceGymFavouriteRequest(true), default)));
    }

    [Fact]
    public async Task TheFilter_IsKept_ReadAndTakenAway_ForTheCallerOnly()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var other = await GymKit.AccountAsync(h, "other");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");

        Assert.Equal(204, Status(await Prefs(h, me).GetFilter(gymId, default)));
        var saved = await Prefs(h, me).SaveFilter(gymId, new DeviceGymMapFilter(["red", "red", "nope"], "6A", null, "crimpy"), default);
        var kept = Body(saved);
        Assert.Equal(["red"], kept.GetProperty("colors").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal("6A", kept.GetProperty("from").GetString());

        Assert.Equal(200, Status(await Prefs(h, me).GetFilter(gymId, default)));
        Assert.Equal(204, Status(await Prefs(h, other).GetFilter(gymId, default)));

        Assert.Equal(204, Status(await Prefs(h, me).ClearFilter(gymId, default)));
        Assert.Equal(204, Status(await Prefs(h, me).GetFilter(gymId, default)));
    }

    [Fact]
    public async Task AnEmptyFilter_LeavesNothingKept()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        await Prefs(h, me).SaveFilter(gymId, new DeviceGymMapFilter(["red"], null, null, null), default);

        Assert.Equal(204, Status(await Prefs(h, me).SaveFilter(gymId, new DeviceGymMapFilter([], null, null, null), default)));
        Assert.Equal(204, Status(await Prefs(h, me).GetFilter(gymId, default)));
    }

    private static DeviceGymPreferencesController Prefs(WallTestHarness h, User who) => new(GymPreferenceTests.As(h, who));

    private static async Task<bool> IsFavouriteAsync(WallTestHarness h, User who, Guid gymId)
    {
        var reads = new GymReadsController(GymKit.ServiceAs(h, who), GymPreferenceTests.As(h, who));
        return Body(await reads.Get(gymId, default)).GetProperty("isFavourite").GetBoolean();
    }

    private static async Task<bool> ListedAsFavouriteAsync(WallTestHarness h, User who, Guid gymId)
    {
        var reads = new GymReadsController(GymKit.ServiceAs(h, who), GymPreferenceTests.As(h, who));
        var gyms = Body(await reads.List(0, 20, default)).GetProperty("gyms").EnumerateArray();
        return gyms.Single(g => g.GetProperty("id").GetGuid() == gymId).GetProperty("isFavourite").GetBoolean();
    }

    private static int Status(IActionResult result) => result switch
    {
        OkObjectResult => 200,
        NoContentResult => 204,
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => 0,
    };

    private static JsonElement Body(IActionResult result) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
}
