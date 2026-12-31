// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>The app's two reads give the website's entries and the same number.</summary>
public sealed class AttentionApiTests
{
    [Fact]
    public async Task TheListAndTheCount_Agree_AndAnEntrySaysWhereItOpensAndWhatCanBeAnswered()
    {
        using var h = new WallTestHarness();
        var world = await AttentionWorld.SeedAsync(h);
        var controller = new DeviceAttentionController(AttentionKit.As(h, world.Admin));

        var list = Assert.IsType<DeviceAttention>(Assert.IsType<OkObjectResult>(await controller.List(default)).Value);
        var count = Assert.IsType<DeviceAttentionCount>(Assert.IsType<OkObjectResult>(await controller.Count(default)).Value);

        Assert.Equal(list.Count, count.Count);
        Assert.Equal(list.Count, list.Entries.Count);
        var suggestion = list.Entries.Single(e => e.Kind == "GymSuggestion");
        Assert.Equal("PeopleAsking", suggestion.Group);
        Assert.Equal("/administration/gym-requests", suggestion.Path);
        Assert.Equal(["Approve", "Decline"], suggestion.Answers);
    }
}
