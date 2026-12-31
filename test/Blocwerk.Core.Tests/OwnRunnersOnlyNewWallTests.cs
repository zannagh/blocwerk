// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.OwnRunners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The switch from a wall's first moment: the tick on the create page, and a demo copy.</summary>
public class OwnRunnersOnlyNewWallTests
{
    [Fact]
    public async Task AWallCreatedWithTheTick_HasTheSwitchFromTheStart()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var id = Guid.NewGuid();

        await h.WallService.CreateFromFormAsync(id, "Mine", null, 0, null, null, false, CancellationToken.None, onlyOwnRunners: true);

        await using var db = h.CreateContext();
        Assert.True(await OwnRunnersOnlyWalls.In(db).AnyAsync(w => w == id));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ADemoCopy_TakesTheSwitchOver(bool wallSwitch, bool gymSwitch)
    {
        var source = new Wall { Name = "Source", OnlyOwnRunners = wallSwitch };

        var demo = DemoWallShell.Build(source, Guid.NewGuid(), live: false, DemoLookOver.None, gymSwitch);

        Assert.True(demo.OnlyOwnRunners);
    }
}
