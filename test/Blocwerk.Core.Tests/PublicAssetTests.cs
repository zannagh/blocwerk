// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Capture;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The public audience may fetch only the bytes its documents list, from a public wall, never a person's, and never with
/// the photo's metadata; only its answers may be kept by a shared cache.
/// </summary>
public sealed class PublicAssetTests
{
    [Fact]
    public async Task OnAPublicWall_AnAnonymousReader_GetsTheLivePanelPhotoAndTheWallPhoto()
    {
        using var f = await PublicFixtureAsync();

        foreach (var sha in new[] { f.Seeded.Panel, f.Seeded.WallPhoto })
        {
            var asset = await f.Resolver().ResolveAsync(f.Harness.WallId, sha, null, default);
            Assert.NotNull(asset);
            Assert.True(asset.ListedForPublic, sha);
        }
    }

    [Fact]
    public async Task OnAPublicWall_NoPersonsAsset_AndNo3DFile_IsFound_WhateverTheSha()
    {
        using var f = await PublicFixtureAsync();
        var s = f.Seeded;

        foreach (var sha in new[] { s.ResetPhoto, s.Gallery, s.VideoThumbnail, s.DraftVideoThumbnail, s.Texture, s.Mask, s.Splat, s.SplatLod })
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
        var etag = (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel)).Response.Headers.ETag.ToString();
        var revalidated = await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, configure: h => h.Request.Headers.IfNoneMatch = etag);
        Assert.Equal(StatusCodes.Status304NotModified, revalidated.Response.StatusCode);

        await SetPublicAsync(f, false);

        // The kept copy is asked about again before every reuse, and the answer is now a refusal, not a 304.
        var afterwards = await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, configure: h => h.Request.Headers.IfNoneMatch = etag);
        Assert.Null(await f.Resolver().ResolveAsync(f.Harness.WallId, f.Seeded.Panel, null, default));
        Assert.Equal(StatusCodes.Status404NotFound, afterwards.Response.StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel)).Response.StatusCode);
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
    public async Task OnlyAnAnswerToThePublicGrant_MayBeKeptByASharedCache()
    {
        using var f = await PublicFixtureAsync();
        var wall = f.Harness.WallId;

        var anonymous = await f.GetAsync(wall, f.Seeded.Panel);
        var anonymousSized = await f.GetAsync(wall, f.Seeded.Panel, width: 640);
        var shared = await f.GetAsync(wall, f.Seeded.Panel, token: AssetRouteFixture.ShareToken);
        f.Caller = f.Harness.Owner;
        var member = await f.GetAsync(wall, f.Seeded.Panel);
        var memberSized = await f.GetAsync(wall, f.Seeded.Panel, width: 640);

        Assert.Equal("public, no-cache", anonymous.Response.Headers.CacheControl.ToString());
        Assert.Equal("public, no-cache", anonymousSized.Response.Headers.CacheControl.ToString());
        Assert.Contains("Cookie", anonymous.Response.Headers.Vary.ToString(), StringComparison.Ordinal);
        Assert.Equal(ImageResponse.MutableCacheControl, shared.Response.Headers.CacheControl.ToString());
        Assert.Equal(ImageResponse.MutableCacheControl, member.Response.Headers.CacheControl.ToString());
        Assert.Equal(ImageResponse.MutableCacheControl, memberSized.Response.Headers.CacheControl.ToString());
        Assert.NotEqual(member.Response.Headers.ETag.ToString(), anonymous.Response.Headers.ETag.ToString());
    }

    [Fact]
    public async Task APhotoStoredWithALocation_ReachesThePublicWithoutIt_AndAMemberAsStored()
    {
        using var f = await PublicFixtureAsync();
        var stored = PrivacyPhotos.GpsJpeg();
        Assert.True(StoredPhotoSanitizer.Inspect(stored).HasLocation);
        var sha = AssetRouteFixture.Hex(stored);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.Where(w => w.Id == f.Harness.WallId).ExecuteUpdateAsync(s => s
                .SetProperty(w => w.Photo, stored)
                .SetProperty(w => w.PhotoSha256, ContentHash.Of(stored))
                .SetProperty(w => w.PhotoContentType, "image/jpeg"));
        }

        var anonymous = await f.GetAsync(f.Harness.WallId, sha);
        var anonymousSized = await f.GetAsync(f.Harness.WallId, sha, width: 2560);
        var head = await f.GetAsync(f.Harness.WallId, sha, method: "HEAD");
        f.Caller = f.Harness.Owner;
        var member = await f.GetAsync(f.Harness.WallId, sha);

        var served = AssetRouteFixture.Body(anonymous);
        Assert.Equal(StatusCodes.Status200OK, anonymous.Response.StatusCode);
        Assert.NotEmpty(served);
        Assert.False(StoredPhotoSanitizer.Inspect(served).HasLocation);
        Assert.False(StoredPhotoSanitizer.Inspect(served).NeedsCleaning);
        Assert.False(StoredPhotoSanitizer.Inspect(AssetRouteFixture.Body(anonymousSized)).HasLocation);
        Assert.Equal(served.LongLength, head.Response.ContentLength);
        Assert.Equal(stored, AssetRouteFixture.Body(member));
    }

    [Fact]
    public void APhotoThatCannotBeCleaned_IsRefusedToThePublic()
    {
        Assert.Null(PublicPhotoCleaner.Clean("0000-not-an-image", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]));
    }

    [Fact]
    public void EveryAssetKind_IsListedAsPublicOrNot()
    {
        var listed = Enum.GetValues<AssetKind>().ToDictionary(k => k, PublicAssetKinds.Lists);

        Assert.Equal(
            new[] { AssetKind.Panel, AssetKind.WallPhoto }.Order(),
            listed.Where(p => p.Value).Select(p => p.Key).Order());
        Assert.Equal(9, listed.Count);
    }

    private static async Task<AssetRouteFixture> PublicFixtureAsync()
    {
        var f = new AssetRouteFixture();
        await f.SeedAsync();
        f.Caller = null;
        await using (var db = f.Harness.CreateContext())
        {
            // Even the active model's files stay closed: no public document lists them yet.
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
