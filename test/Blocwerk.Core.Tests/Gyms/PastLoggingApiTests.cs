// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The app's answers about a past session open for logging: they name its activity, where its ticks are listed.</summary>
public sealed class PastLoggingApiTests
{
    [Fact]
    public async Task OpenAndLogging_NameTheSessionsActivity()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var api = new MePastLoggingController(kit.Sessions);

        var opened = Answer(await api.Open(new PastSessionRequest { GymId = kit.World.GymId, StartedAt = "2026-03-09T18:00:00+01:00", Minutes = 90 }));
        var logging = Answer(await api.Logging());

        var stored = await kit.Sessions.GetLoggingSessionAsync();
        Assert.NotNull(stored?.ActivityId);
        Assert.Equal(stored.ActivityId, opened.ActivityId);
        Assert.Equal(stored.ActivityId, logging.ActivityId);
        Assert.Equal(opened.Id, logging.Id);
    }

    private static PlacedSessionResponse Answer(IActionResult result) =>
        Assert.IsType<PlacedSessionResponse>(Assert.IsType<OkObjectResult>(result).Value);
}
