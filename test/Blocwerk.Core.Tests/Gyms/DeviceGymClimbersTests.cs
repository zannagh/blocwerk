// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The switch "climbers can add boulders and mark them as gone" from the app.</summary>
public sealed class DeviceGymClimbersTests
{
    [Fact]
    public async Task AnAdminOfTheGym_SwitchesIt_AndTheGymSaysSo()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);

        Assert.False(await ReadAsync(h, owner, gymId));
        Assert.IsType<NoContentResult>(await SetAsync(h, owner, gymId, true));
        Assert.True(await ReadAsync(h, await GymKit.AccountAsync(h, "climber"), gymId));
        Assert.IsType<NoContentResult>(await SetAsync(h, owner, gymId, false));
        Assert.False(await ReadAsync(h, owner, gymId));
    }

    [Fact]
    public async Task AModerator_AStranger_AndAnAppAdmin_AreRefused_AndABodyWithoutAnswerIsA400()
    {
        using var h = new WallTestHarness();
        var moderator = await GymKit.AccountAsync(h, "moderator");
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator));

        foreach (var who in new[] { moderator, await GymKit.AccountAsync(h, "stranger"), await GymKit.AccountAsync(h, "site", appAdmin: true) })
        {
            Assert.Equal(403, DeviceSectionBoulderKit.Status(await SetAsync(h, who, gymId, true)));
        }

        Assert.Equal(400, DeviceSectionBoulderKit.Status(await SetAsync(h, owner, gymId, null)));
        Assert.Equal(400, DeviceSectionBoulderKit.Status(await As(h, owner).SetClimbersAddBoulders(gymId, null, default)));
        Assert.Equal(404, DeviceSectionBoulderKit.Status(await SetAsync(h, owner, Guid.NewGuid(), true)));
        Assert.False(await ReadAsync(h, owner, gymId));
    }

    [Fact]
    public async Task OverHttp_TheSwitchAndTheGym_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, owner) = await GymKit.GymAsync(h);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IGymService>(GymKit.ServiceAs(h, owner))
            .AddSingleton<IGymPreferenceService>(GymPreferenceTests.As(h, owner)));

        await host.AnswersAsDescribedAsync("PUT", $"/api/v1/gyms/{gymId}/climbers-add-boulders", """{"allowed":true}""");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/gyms/{gymId}");

        Assert.True(await ReadAsync(h, owner, gymId));
    }

    private static DeviceGymsController As(WallTestHarness h, User who) => new(GymKit.ServiceAs(h, who), GymPreferenceTests.As(h, who));

    private static Task<IActionResult> SetAsync(WallTestHarness h, User who, Guid gymId, bool? allowed) =>
        As(h, who).SetClimbersAddBoulders(gymId, new DeviceGymClimbersRequest(allowed), default);

    private static async Task<bool> ReadAsync(WallTestHarness h, User who, Guid gymId) =>
        DeviceSectionBoulderKit.Ok<DeviceGym>(
            await new GymReadsController(GymKit.ServiceAs(h, who), GymPreferenceTests.As(h, who)).Get(gymId, default)).ClimbersAddBoulders;
}
