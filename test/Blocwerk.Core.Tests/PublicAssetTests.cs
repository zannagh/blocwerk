// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.Resolution;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The public audience may fetch only the bytes its documents list, from a public wall, and never a person's.</summary>
public sealed class PublicAssetTests
{
    [Fact]
    public async Task OnAPublicWall_AnAnonymousReader_GetsPanelWallPhotoAndTheActive3DModelFiles()
    {
        using var f = await PublicFixtureAsync();
        var seeded = f.Seeded;

        foreach (var sha in new[] { seeded.Panel, seeded.WallPhoto, seeded.Texture, seeded.Mask, seeded.Splat, seeded.SplatLod })
        {
            var asset = await f.Resolver().ResolveAsync(f.Harness.WallId, sha, null, default);
            Assert.NotNull(asset);
            Assert.True(asset.ListedForPublic, sha);
        }
    }

    [Fact]
    public async Task OnAPublicWall_NoPersonsAsset_IsFound_WhateverTheSha()
    {
        using var f = await PublicFixtureAsync();
        var seeded = f.Seeded;

        foreach (var sha in new[] { seeded.ResetPhoto, seeded.Gallery, seeded.VideoThumbnail, seeded.DraftVideoThumbnail })
        {
            Assert.Null(await f.Resolver().ResolveAsync(f.Harness.WallId, sha, null, default));
        }
    }

    [Fact]
    public async Task APrivateWalls_Sha_OnAPublicWallsPath_IsNotFound()
    {
        using var f = await PublicFixtureAsync();

        Assert.Null(await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.OtherWallPanel, null, default));
        Assert.Null(await f.Resolver().ResolveAsync(f.Seeded.OtherWallId, f.Seeded.OtherWallPanel, null, default));
    }

    [Fact]
    public async Task APrivateWall_GivesNothingToAnAnonymousReader()
    {
        using var f = await PublicFixtureAsync();
        await SetPublicAsync(f, false);

        Assert.Null(await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.Panel, null, default));
    }

    [Fact]
    public async Task AnOldModelsFiles_AreNotPublic()
    {
        using var f = await PublicFixtureAsync();
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallGeometryModels.ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, false));
        }

        Assert.Null(await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.Texture, null, default));
        Assert.Null(await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.Splat, null, default));
    }

    [Fact]
    public async Task AMemberAndAShareLinkReader_AreNotPublicReaders_AndKeepTheirOwnAccess()
    {
        using var f = await PublicFixtureAsync();
        f.Caller = f.Harness.Owner;
        var member = await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.Gallery, null, default);
        f.Caller = null;
        var shared = await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.Gallery, AssetRouteFixture.ShareToken, default);

        Assert.NotNull(member);
        Assert.False(member.ListedForPublic);
        Assert.NotNull(shared);
        Assert.False(shared.ListedForPublic);
    }

    [Fact]
    public void EveryAssetKind_IsListedAsPublicOrNot()
    {
        var listed = Enum.GetValues<AssetKind>().ToDictionary(k => k, PublicAssetKinds.Lists);

        Assert.Equal(
            new[] { AssetKind.Panel, AssetKind.WallPhoto, AssetKind.Texture, AssetKind.Mask, AssetKind.Splat }.Order(),
            listed.Where(p => p.Value).Select(p => p.Key).Order());
        Assert.False(listed[AssetKind.Gallery]);
        Assert.False(listed[AssetKind.ResetPhoto]);
        Assert.False(listed[AssetKind.ScanFile]);
        Assert.False(listed[AssetKind.VideoThumbnail]);
    }

    private static async Task<AssetRouteFixture> PublicFixtureAsync()
    {
        var f = new AssetRouteFixture();
        await f.SeedAsync();
        f.Caller = null;
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallGeometryModels.ExecuteUpdateAsync(s => s.SetProperty(m => m.IsActive, true));
        }

        await SetPublicAsync(f, true);
        return f;
    }

    private static async Task SetPublicAsync(AssetRouteFixture f, bool isPublic)
    {
        await using var db = f.Harness.CreateContext();
        (await db.Walls.FirstAsync(w => w.Id == f.Harness.WallId)).IsPublic = isPublic;
        await db.SaveChangesAsync();
    }
}
