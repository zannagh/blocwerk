// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>Wherever colours are planned from (after a wall update, in the look-over), no photo of such a wall is read.</summary>
public class OwnRunnersOnlyColourTests
{
    [Fact]
    public async Task APlanForSuchAWall_ReadsNoHoldFromItsPhoto()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var proposer = new HoldColorProposer();
        await using var db = h.CreateContext();
        Assert.NotEmpty((await proposer.PlanAsync(db, h.WallId)).Entries);
        await OwnOnlySwitch.SetAsync(h, h.WallId);

        Assert.Empty((await proposer.PlanAsync(db, h.WallId)).Entries);
    }
}
