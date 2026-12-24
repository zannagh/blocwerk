// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A new hold can carry its smooth outline's control points, its name and the kickboard mark; all optional.</summary>
public sealed class HoldAddFieldsTests
{
    [Fact]
    public async Task AnAddedHold_IsStoredAsAnUpdateStoresIt()
    {
        using var f = new PanelCropFixture();
        await HoldAddScenario.AnAddedHoldIsStoredAsAnUpdateStoresItAsync(f);
    }

    /// <summary>What older builds send, and null for each.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(""","shapeControlPoints":null,"name":null,"isOnKickboard":null""")]
    public async Task WithoutTheNewFields_TheHoldIsStoredAsBefore(string fields)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();

        var (_, added) = await HoldAddScenario.AddAsync(f, $""","shapePoints":{HoldAddScenario.Corners}{fields}""");

        Assert.Equal(HoldAddScenario.Offsets(HoldAddScenario.Points), HoldAddScenario.Offsets(added.ShapePoints));
        Assert.Null(added.ShapeControlPoints);
        Assert.Null(added.Name);
        Assert.False(added.IsOnKickboard);
    }

    /// <summary>The rules of an update: control points need an outline beside them, and at least three.</summary>
    [Fact]
    public async Task ControlPointsWithoutAnOutline_OrTooFew_AreNotStored()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();

        var (_, circle) = await HoldAddScenario.AddAsync(f, $""","shapeControlPoints":{HoldAddScenario.Corners}""");
        var (_, plain) = await HoldAddScenario.AddAsync(
            f, $$""","shapePoints":{{HoldAddScenario.Corners}},"shapeControlPoints":[{"dx":0.01,"dy":0.01},{"dx":0.02,"dy":0.01}]""");

        Assert.Null(circle.ShapePoints);
        Assert.Null(circle.ShapeControlPoints);
        Assert.Equal(HoldAddScenario.Offsets(HoldAddScenario.Points), HoldAddScenario.Offsets(plain.ShapePoints));
        Assert.Null(plain.ShapeControlPoints);
    }

    [Fact]
    public async Task AddHoldAsync_StoresTheSame()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var walls = new WallService(h.DbContextFactory, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance);

        var id = (await walls.AddHoldAsync(
            h.WallId, 0.3, 0.4, 0.03, null, shapePoints: HoldAddScenario.Points, shapeControlPoints: HoldAddScenario.Points, name: "Big jug", isOnKickboard: true)).Id;

        await using var db = h.CreateContext();
        var stored = (await db.Holds.FindAsync(id))!;
        Assert.True(HoldOutlineSpline.IsSmooth(stored));
        Assert.Equal(HoldAddScenario.Offsets(HoldAddScenario.Points), HoldAddScenario.Offsets(stored.ShapeControlPoints));
        Assert.Equal(("Big jug", true), (stored.Name, stored.IsOnKickboard));
    }
}
