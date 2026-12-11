// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// Only an app admin makes, refreshes or looks over a demo: a wall owner, a member or an app admin of nothing gets a
/// refusal from every call, and the card shows nothing to them.
/// </summary>
public sealed class DemoAdminServiceTests
{
    [Fact]
    public async Task AnAppAdmin_MakesADemo_AndTheCardShowsItOnBothWalls()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);

        var made = await demos.CreateAsync(h.WallId, CancellationToken.None);

        var onSource = await demos.CardAsync(h.WallId, CancellationToken.None);
        Assert.Equal((false, made.WallId, made.ShareToken), (onSource.IsDemo, onSource.DemoWallId, onSource.ShareToken));
        var onDemo = await demos.CardAsync(made.WallId, CancellationToken.None);
        Assert.Equal((true, h.WallId, "Test Wall"), (onDemo.IsDemo, onDemo.SourceWallId, onDemo.SourceName));
        Assert.True(await demos.IsAppAdminAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ASecondDemoOfTheSameWall_IsRefused()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);
        await demos.CreateAsync(h.WallId, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => demos.CreateAsync(h.WallId, CancellationToken.None));
    }

    [Fact]
    public async Task NobodyButAnAppAdmin_MakesRefreshesOrLooksOver()
    {
        using var h = new WallTestHarness();
        var (s, demos) = await DemoAdminScenario.SeedAsync(h, ownerIsAppAdmin: false);
        var made = await DemoSourceScenario.CopyAsync(h);
        var edit = new Core.Demo.DemoLookOverEdit(DemoLookOverKind.BoulderName, "Crimp line", "Line", DemoPhotoChoice.Keep);

        foreach (var who in new[] { h.Owner, s.Anna })
        {
            h.ActingUser = who;
            Assert.False(await demos.IsAppAdminAsync(CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.CreateAsync(h.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.RefreshAsync(made.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.CardAsync(made.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.LookOverAsync(made.WallId, CancellationToken.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => demos.SaveLookOverAsync(made.WallId, [edit], CancellationToken.None));
        }

        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Walls.IgnoreQueryFilters().CountAsync(w => w.IsDemo));
        Assert.False(await db.DemoLookOverChoices.AnyAsync());
    }

    [Fact]
    public async Task ARefreshOfAWallThatIsNotADemo_IsRefused()
    {
        using var h = new WallTestHarness();
        var (_, demos) = await DemoAdminScenario.SeedAsync(h);

        await Assert.ThrowsAsync<InvalidOperationException>(() => demos.RefreshAsync(h.WallId, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => demos.LookOverAsync(h.WallId, CancellationToken.None));
    }
}
