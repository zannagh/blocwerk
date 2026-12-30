// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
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

    [Theory]
    [InlineData(null, false)]
    [InlineData("1", false)]
    [InlineData("ios/0.3.0 (contract 1.3.0)", false)]
    [InlineData("ios/0.4.0 (contract 1.4.0)", true)]
    [InlineData("ios/1.0.0 (contract 2.0.0)", true)]
    public async Task AKeptLevel_IsGivenOnlyToAnAppThatKnowsLevels(string? client, bool given)
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        var level = $"level:{Guid.NewGuid()}";
        await GymPreferenceTests.As(h, me).SaveFilterAsync(gymId, new GymFilterMemory(["red"], level, level, null));

        var read = Body(await Prefs(h, me, client).GetFilter(gymId, default));

        Assert.Equal("red", read.GetProperty("colors")[0].GetString());
        Assert.Equal(given ? level : null, read.GetProperty("from").GetString());
        Assert.Equal(given ? level : null, read.GetProperty("to").GetString());

        await GymPreferenceTests.As(h, me).SaveFilterAsync(gymId, new GymFilterMemory([], level, null, null));
        Assert.Equal(given ? 200 : 204, Status(await Prefs(h, me, client).GetFilter(gymId, default)));
    }

    [Fact]
    public async Task AnOlderApp_LeavesTheKeptLevels_UntilItSendsAGrade()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        var kept = GymPreferenceTests.As(h, me);
        var level = $"level:{Guid.NewGuid()}";
        await kept.SaveFilterAsync(gymId, new GymFilterMemory(["red"], level, null, "crimpy"));

        var saved = Body(await Prefs(h, me).SaveFilter(gymId, new DeviceGymMapFilter(["blue"], null, null, null), default));
        Assert.Null(saved.GetProperty("from").GetString());
        var after = await kept.FilterAsync(gymId);
        Assert.Equal(("blue", level, (string?)null, (string?)null), (Assert.Single(after!.Colors), after.From, after.To, after.Like));

        Assert.Equal(204, Status(await Prefs(h, me).SaveFilter(gymId, new DeviceGymMapFilter([], null, null, null), default)));
        Assert.Equal(level, (await kept.FilterAsync(gymId))!.From);

        await Prefs(h, me).SaveFilter(gymId, new DeviceGymMapFilter([], null, "6A", null), default);
        after = await kept.FilterAsync(gymId);
        Assert.Equal(((string?)null, "6A"), (after!.From, after.To));
    }

    [Fact]
    public async Task AnAppThatKnowsLevels_KeepsAndClearsThem()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        var level = $"level:{Guid.NewGuid()}";
        var app = Prefs(h, me, "ios/0.4.0 (contract 1.4.0)");

        var saved = Body(await app.SaveFilter(gymId, new DeviceGymMapFilter(["red"], level, null, null), default));
        Assert.Equal(level, saved.GetProperty("from").GetString());

        await app.SaveFilter(gymId, new DeviceGymMapFilter(["red"], null, null, null), default);
        Assert.Null((await GymPreferenceTests.As(h, me).FilterAsync(gymId))!.From);
    }

    private static DeviceGymPreferencesController Prefs(WallTestHarness h, User who, string? client = null)
    {
        var http = new DefaultHttpContext();
        if (client is not null)
        {
            http.Request.Headers["X-Blocwerk-Client"] = client;
        }

        return new(GymPreferenceTests.As(h, who)) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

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
