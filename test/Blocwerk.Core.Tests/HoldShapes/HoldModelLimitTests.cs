// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using SkiaSharp;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>One person can't fill the disk the photos and login keys are on.</summary>
public sealed class HoldModelLimitTests
{
    private static readonly long One = GlbRewriter.Rewrite(HoldModelScene.Glb()).Length;

    [Theory]
    [InlineData("MaxBytesPerWall")]
    [InlineData("MaxTotalBytes")]
    public async Task AFullStore_RefusesAnotherShape_ButNotAReplacement(string limit)
    {
        using var s = await HoldModelScene.CreateAsync((limit, One + (One / 2)));
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());

        var refused = await Assert.ThrowsAnyAsync<UserFacingException>(
            () => s.Service().SetModelAsync(s.WallId, s.ProductId, B, HoldModelScene.Glb(SKColors.Blue)));
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb(SKColors.Blue));

        Assert.Contains("3D shape", refused.Message);
        Assert.Single(s.StoredFiles());
    }

    [Fact]
    public async Task TooManyUploadsInAnHour_AreRefused()
    {
        using var s = await HoldModelScene.CreateAsync(("UploadsPerHour", 2));
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb(SKColors.Blue));

        await Assert.ThrowsAnyAsync<UserFacingException>(
            () => s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb()));
    }

    [Fact]
    public async Task ANearlyFullDisk_StoresNothing()
    {
        using var s = await HoldModelScene.CreateAsync(("MinFreeDiskBytes", long.MaxValue));

        await Assert.ThrowsAnyAsync<UserFacingException>(
            () => s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb()));

        Assert.Empty(s.StoredFiles());
    }
}
