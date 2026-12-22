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
    public async Task APhotoThatCannotBeCleaned_IsRefusedAlike_ForGetHeadSizedAndConditionalRequests()
    {
        using var f = await PublicFixtureAsync();
        byte[] stored = [9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 9, 8, 7, 6, 5, 4];
        var sha = AssetRouteFixture.Hex(stored);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.Where(w => w.Id == f.Harness.WallId).ExecuteUpdateAsync(s => s
                .SetProperty(w => w.Photo, stored)
                .SetProperty(w => w.PhotoSha256, ContentHash.Of(stored))
                .SetProperty(w => w.PhotoContentType, "image/jpeg"));
        }

        var wall = f.Harness.WallId;
        var answers = new[]
        {
            await f.GetAsync(wall, sha),
            await f.GetAsync(wall, sha, method: "HEAD"),
            await f.GetAsync(wall, sha, width: 640),
            await f.GetAsync(wall, sha, width: 640, method: "HEAD"),
            await f.GetAsync(wall, sha, configure: h => h.Request.Headers.IfNoneMatch = $"\"{sha}-public\""),
            await f.GetAsync(wall, sha, width: 640, configure: h => h.Request.Headers.IfNoneMatch = $"\"{sha}-640-public\""),
        };

        Assert.All(answers, a => Assert.Equal(StatusCodes.Status404NotFound, a.Response.StatusCode));
    }

    [Fact]
    public void ThePublicCopy_HasNoThumbnail_NoColourProfile_AndNoOtherSegment()
    {
        var plain = TestImages.Noise(64, 48);
        byte[] jfifWithThumbnail = [0xFF, 0xE0, 0x00, 0x13, .. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 1, 1, 0xAA, 0xBB, 0xCC];
        byte[] jfxx = [0xFF, 0xE0, 0x00, 0x0B, .. "JFXX\0"u8, 0x13, 1, 1, 0xDD];
        byte[] icc = [0xFF, 0xE2, 0x00, 0x20, .. "ICC_PROFILE\0"u8, 1, 1, .. "desc Camera-9000"u8];
        byte[] stored = [0xFF, 0xD8, .. jfifWithThumbnail, .. jfxx, .. icc, .. plain.AsSpan(2)];

        var served = PublicPhotoCleaner.Clean(AssetRouteFixture.Hex(stored), stored)!;
        var kept = StoredPhotoSanitizer.Sanitize(stored);
        var text = System.Text.Encoding.Latin1.GetString(served);

        Assert.DoesNotContain("ICC_PROFILE", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Camera-9000", text, StringComparison.Ordinal);
        Assert.DoesNotContain("JFXX", text, StringComparison.Ordinal);
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 }, served[..6]);
        Assert.Equal(new byte[] { 0, 0 }, served[18..20]);

        // What is stored for members is cleaned as before: the colour profile stays.
        Assert.Contains("ICC_PROFILE", System.Text.Encoding.Latin1.GetString(kept), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARendition_IsCleanedToo_AndAHead_DoesNotRenderOne()
    {
        using var f = await PublicFixtureAsync();
        var stored = ExifJpeg.Build(TestImages.Noise(2700, 1400));
        Assert.True(StoredPhotoSanitizer.Inspect(stored).HasLocation);
        var sha = AssetRouteFixture.Hex(stored);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Walls.Where(w => w.Id == f.Harness.WallId).ExecuteUpdateAsync(s => s
                .SetProperty(w => w.Photo, stored)
                .SetProperty(w => w.PhotoSha256, ContentHash.Of(stored))
                .SetProperty(w => w.PhotoContentType, "image/jpeg"));
        }

        var head = await f.GetAsync(f.Harness.WallId, sha, width: 640, method: "HEAD");
        var renderedByHead = Directory.Exists(f.VariantRoot) && Directory.EnumerateFiles(f.VariantRoot, "*", SearchOption.AllDirectories).Any();
        var sized = await f.GetAsync(f.Harness.WallId, sha, width: 640);
        var headAfter = await f.GetAsync(f.Harness.WallId, sha, width: 640, method: "HEAD");

        var body = AssetRouteFixture.Body(sized);
        Assert.Equal(StatusCodes.Status200OK, head.Response.StatusCode);
        Assert.False(renderedByHead);
        Assert.Equal(StatusCodes.Status200OK, sized.Response.StatusCode);
        Assert.True(body.Length < stored.Length / 2, "a rendition, not the stored photo");
        Assert.True(StoredPhotoSanitizer.IsCleanForPublic(body));
        var renditionText = System.Text.Encoding.Latin1.GetString(body);
        Assert.False(StoredPhotoSanitizer.Inspect(body).HasLocation);
        Assert.DoesNotContain("Exif", renditionText, StringComparison.Ordinal);
        Assert.DoesNotContain("iPhone", renditionText, StringComparison.Ordinal);
        Assert.Contains("iPhone", System.Text.Encoding.Latin1.GetString(stored), StringComparison.Ordinal);
        Assert.Equal(PublicPhotoCleaner.Find($"{sha}-640"), body);
        Assert.Equal(StatusCodes.Status200OK, headAfter.Response.StatusCode);
        Assert.Null(headAfter.Response.ContentLength);
        Assert.Null(head.Response.ContentLength);
    }

    [Fact]
    public async Task AWarmedCleanedCopy_IsNotServed_OnceTheWallIsPrivate()
    {
        using var f = await PublicFixtureAsync();
        Assert.Equal(StatusCodes.Status200OK, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status200OK, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, width: 640)).Response.StatusCode);
        Assert.NotNull(PublicPhotoCleaner.Find(f.Seeded.Panel));

        await SetPublicAsync(f, false);

        Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, width: 640)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, method: "HEAD")).Response.StatusCode);
        Assert.Equal(
            StatusCodes.Status404NotFound,
            (await f.GetAsync(f.Harness.WallId, f.Seeded.Panel, width: 640, method: "HEAD")).Response.StatusCode);
    }

    [Fact]
    public void ThePublicCopy_KeepsOnlyKnownJpegSegments_AndTheAdobeColourMarker()
    {
        var plain = TestImages.Noise(64, 48);
        byte[] reserved = [0xFF, 0xF0, 0x00, 0x0B, .. "SECRETSEG"u8];
        byte[] jpgN = [0xFF, 0xF7, 0x00, 0x0A, .. "JPGNDATA"u8];
        byte[] adobe = [0xFF, 0xEE, 0x00, 0x0E, .. "Adobe"u8, 0, 100, 0, 0, 0, 0, 1];
        byte[] comment = [0xFF, 0xFE, 0x00, 0x09, .. "COMMENT"u8];
        byte[] stored = [0xFF, 0xD8, .. reserved, .. jpgN, .. adobe, .. comment, .. plain.AsSpan(2)];

        var served = PublicPhotoCleaner.Clean(AssetRouteFixture.Hex(stored), stored)!;
        var text = System.Text.Encoding.Latin1.GetString(served);

        Assert.DoesNotContain("SECRETSEG", text, StringComparison.Ordinal);
        Assert.DoesNotContain("JPGNDATA", text, StringComparison.Ordinal);
        Assert.DoesNotContain("COMMENT", text, StringComparison.Ordinal);
        Assert.Contains("Adobe", text, StringComparison.Ordinal);
        Assert.True(StoredPhotoSanitizer.IsCleanForPublic(served));
    }

    [Fact]
    public void OnlyOneAdobeMarker_InItsStandardForm_ReachesThePublicCopy()
    {
        var plain = TestImages.Noise(64, 48);
        byte[] standard = [0xFF, 0xEE, 0x00, 0x0E, .. "Adobe"u8, 0, 100, 0, 0, 0, 0, 1];
        byte[] second = [0xFF, 0xEE, 0x00, 0x0E, .. "Adobe"u8, 0, 101, 0, 0, 0, 0, 2];
        byte[] oversized = [0xFF, 0xEE, 0x00, 0x1B, .. "Adobe"u8, 0, 100, 0, 0, 0, 0, 1, .. "SMUGGLED-DATA"u8];
        byte[] withTwo = [0xFF, 0xD8, .. standard, .. second, .. plain.AsSpan(2)];
        byte[] withOversized = [0xFF, 0xD8, .. oversized, .. plain.AsSpan(2)];

        var two = System.Text.Encoding.Latin1.GetString(PublicPhotoCleaner.Clean(AssetRouteFixture.Hex(withTwo), withTwo)!);
        var big = System.Text.Encoding.Latin1.GetString(PublicPhotoCleaner.Clean(AssetRouteFixture.Hex(withOversized), withOversized)!);

        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(two, "Adobe").Count);
        Assert.DoesNotContain("Adobe", big, StringComparison.Ordinal);
        Assert.DoesNotContain("SMUGGLED-DATA", big, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnimatedWebp_IsRefusedToThePublic()
    {
        static byte[] Chunk(string fourCc, params byte[] payload) =>
            [.. System.Text.Encoding.ASCII.GetBytes(fourCc), (byte)payload.Length, 0, 0, 0, .. payload];
        byte[] body =
        [
            .. "WEBP"u8,
            .. Chunk("VP8X", 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0),
            .. Chunk("ANIM", 0, 0, 0, 0, 0, 0),
            .. Chunk("ANMF", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        ];
        byte[] webp = [.. "RIFF"u8, (byte)body.Length, 0, 0, 0, .. body];

        Assert.True(Blocwerk.Core.Capture.ImageMetadataStripper.CanStrip(webp));
        Assert.Null(PublicPhotoCleaner.Clean("animated-webp", webp));
    }

    [Fact]
    public void TheKeptCopies_AreBoundedInBytes_AndTheLeastRecentlyUsedGoFirst()
    {
        var store = new CleanedPhotoStore(maxBytes: 100);
        store.Keep("a", new byte[40]);
        store.Keep("b", new byte[40]);
        Assert.NotNull(store.Find("a"));

        store.Keep("c", new byte[40]);
        store.Keep("huge", new byte[101]);

        Assert.NotNull(store.Find("a"));
        Assert.Null(store.Find("b"));
        Assert.NotNull(store.Find("c"));
        Assert.Null(store.Find("huge"));
        Assert.Equal(80, store.KeptBytes);
        Assert.Equal(64L * 1024 * 1024, PublicPhotoCleaner.MaxBytes);
    }

    [Fact]
    public async Task AKeptCleanedCopy_IsServedWithoutReadingTheStoredPhotoAgain()
    {
        using var f = await PublicFixtureAsync();
        var first = await f.GetAsync(f.Harness.WallId, f.Seeded.Panel);
        Assert.Equal(StatusCodes.Status200OK, first.Response.StatusCode);
        await using (var db = f.Harness.CreateContext())
        {
            // The row's bytes are replaced under the same hash: a second read of the blob would fail its hash check.
            await db.WallPanels.Where(p => p.Id == f.Seeded.PanelId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Photo, new byte[] { 1 }));
        }

        var second = await f.GetAsync(f.Harness.WallId, f.Seeded.Panel);

        Assert.Equal(StatusCodes.Status200OK, second.Response.StatusCode);
        Assert.Equal(AssetRouteFixture.Body(first), AssetRouteFixture.Body(second));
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
            new[] { AssetKind.Panel, AssetKind.WallPhoto, AssetKind.ScanFile }.Order(),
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
