// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A hold's name over 64 characters is refused with a sentence, for that hold only.</summary>
public sealed class HoldNameTooLongTests
{
    [Fact]
    public void TheSentenceNamesTheLimit() => Assert.Contains($" {Hold.MaxNameLength} ", HoldNameTooLongException.Refusal);

    [Fact]
    public async Task InABatch_OnlyTheHoldsWithTooLongANameAreLeftOut()
    {
        using var f = new PanelCropFixture();
        await HoldNameScenario.OnlyTheHoldsWithTooLongANameAreLeftOutAsync(f);
    }

    /// <summary>The wall's own add, which no batch goes through.</summary>
    [Fact]
    public async Task AddHoldAsync_RefusesIt_AndAddsNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var walls = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance);

        await Assert.ThrowsAsync<HoldNameTooLongException>(() => walls.AddHoldAsync(h.WallId, 0.3, 0.4, 0.03, null, name: HoldNameScenario.TooLong));

        await using var db = h.CreateContext();
        Assert.Empty(db.Holds);
    }

    /// <summary>A hold stacked on a refused one is left out with it, unless the update takes it off its base anyway.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUpdateStackedOnARefusedHold_IsLeftOutToo(bool unstack)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var bad = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = bad, X = 0.2, Y = 0.2, Radius = 0.02, Name = HoldNameScenario.TooLong }],
            Updated = [new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03, StackedOnHoldId = bad, Unstack = unstack }],
        };

        var refused = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchFailed>(await HoldNameScenario.SaveAsync(f, batch), 400);

        Assert.Equal(unstack ? [f.Centre.Id] : [], refused.Saved.Updated);
        Assert.Equal(!unstack, refused.Saved.Refused.ContainsKey(f.Centre.Id));
        Assert.Equal(!unstack, refused.Message.Contains(DevicePanelHoldsController.BaseRefused, StringComparison.Ordinal));
    }

    /// <summary>With a hold somebody else changed in the same batch the answer is the 409, and says both.</summary>
    [Fact]
    public async Task BesideAStaleHold_TheAnswerIsThe409_WithBothReasons()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var bad = Guid.NewGuid();
        var batch = new DevicePanelHoldBatchRequest
        {
            Added = [new DevicePanelHoldAdd { ClientId = bad, X = 0.2, Y = 0.2, Radius = 0.02, Name = HoldNameScenario.TooLong }],
            Updated = [new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03, ExpectedRevision = 99 }],
        };

        var failed = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchFailed>(await HoldNameScenario.SaveAsync(f, batch), 409);

        Assert.Equal($"{HoldNameTooLongException.Refusal} {DevicePanelHoldsController.StaleHolds}", failed.Message);
        Assert.Equal([bad], failed.Saved.Refused.Keys);
        Assert.Equal([f.Centre.Id], failed.Saved.Stale);
    }
}
