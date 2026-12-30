// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.Gyms.SettingPlanKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The app's routes of a gym's setting plan.</summary>
public sealed class DeviceSettingPlanTests
{
    [Fact]
    public async Task WhoRunsTheGym_SetsAndTakesOff_AClimberOnlyReads()
    {
        using var h = new WallTestHarness();
        var k = await CreateAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        var (team, other) = (Routes(k, k.World.Moderator), Routes(k, climber));
        var (gym, ids) = (k.World.GymId, new[] { k.World.SectionId });
        var dates = new DeviceSettingDatesRequest(ids, Ahead(), null, Berlin);

        Assert.Equal(403, Status(await other.Set(gym, dates)));
        Assert.Equal(400, Status(await team.Set(gym, dates with { Day = null })));
        Assert.Equal(400, Status(await team.Set(gym, null)));
        var set = Assert.IsType<OkObjectResult>(await team.Set(gym, dates));
        Assert.Empty(Assert.IsType<DeviceSettingDatesAnswer>(set.Value).NeedsNewDay);

        var read = Assert.IsType<GymSettingPlan>(Assert.IsType<OkObjectResult>(await other.Read(gym)).Value);
        Assert.Equal((false, Ahead()), (read.Runs, Assert.Single(read.Sections).Day!.Value));
        Assert.Equal(404, Status(await other.Read(Guid.NewGuid())));

        Assert.Equal(204, Status(await team.UsualFinish(gym, new DeviceSettingFinishRequest(new TimeOnly(20, 0)))));
        Assert.Equal(204, Status(await team.Clear(gym, new DeviceSettingSectionsRequest(ids))));
        Assert.Null(await k.PlanAsync());
    }

    private static DeviceGymSettingPlanController Routes(SettingPlanKit k, User who) => new(k.As(who));

    private static int Status(IActionResult result) => result switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => 0,
    };
}
