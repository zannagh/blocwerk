// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Who gets a clip whose file may still say where it was filmed: file, preview and mention alike. Strangers never;
/// members only an old one nobody has tried to clean yet; the uploader always.
/// </summary>
public sealed class BetaVideoGrantsTests
{
    private const string Token = "share-me";
    private static readonly byte[] Clip = [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70];

    [Theory]
    [InlineData(ClipStates.Converted, true, true, true)]
    [InlineData(ClipStates.FailedButClean, false, true, true)]
    [InlineData(ClipStates.OldReady, false, true, false)]
    [InlineData(ClipStates.OldFailed, false, true, false)]
    [InlineData(ClipStates.RefusedFailed, false, false, false)]
    [InlineData(ClipStates.RefusedReady, false, false, false)]
    public async Task FilePreviewAndList_Agree_ForEverybody(string state, bool shareLink, bool member, bool tablet)
    {
        using var h = new WallTestHarness();
        var (boulder, clip) = await SeedAsync(h, state);
        var other = await h.AddMemberAsync("other@test", WallRole.Member);

        await AssertGetsAsync(h.BetaVideoService, boulder, clip, token: null, expected: true); // the uploader
        await AssertGetsAsync(h.BetaVideoService, boulder, clip, Token, shareLink);
        h.ActingUser = other;
        await AssertGetsAsync(h.BetaVideoService, boulder, clip, token: null, member);
        await AssertGetsAsync(OnTablet(h), boulder, clip, token: null, tablet);
        h.ActingUser = h.Owner;
        await AssertGetsAsync(OnTablet(h), boulder, clip, token: null, tablet); // not even their own
    }

    [Theory]
    [InlineData(ClipStates.Converted, true)]
    [InlineData(ClipStates.FailedButClean, false)]
    [InlineData(ClipStates.OldReady, false)]
    [InlineData(ClipStates.RefusedReady, false)]
    public async Task AVisitorOfAPublicWall_GetsOnlyAConvertedCleanClip(string state, bool expected)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);
        await ClipStates.PutAsync(w.Harness, clip, state);

        var root = w.Harness.RootContextFactory;
        var access = new PublicVideoAccess(root, new PublicOnlyDbContextFactory(root, Blocwerk.Core.Access.PublicWallsSwitch.On));

        Assert.Equal(expected, await access.MayWatchAsync(clip));
    }

    [Fact]
    public async Task TheUploader_IsTold_ThatNobodyElseSeesTheClip()
    {
        using var h = new WallTestHarness();
        var (boulder, clip) = await SeedAsync(h, ClipStates.RefusedFailed);
        Assert.True(Assert.Single(await h.BetaVideoService.GetVideosAsync(boulder)).OnlyForUploader);

        await ClipStates.PutAsync(h, clip, ClipStates.OldReady);
        Assert.False(Assert.Single(await h.BetaVideoService.GetVideosAsync(boulder)).OnlyForUploader);
    }

    [Fact]
    public async Task ANewClip_IsListedToMembersAsBeingConverted_WithoutItsPreview()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        await h.BetaVideoService.AddVideoAsync(boulder, Clip, "video/mp4", CaptureScenario.TinyJpeg(), "a.mp4");
        h.ActingUser = await h.AddMemberAsync("other@test", WallRole.Member);

        var listed = Assert.Single(await h.BetaVideoService.GetVideosAsync(boulder));

        Assert.Equal((BetaVideoEncodingStatus.Pending, false, false), (listed.EncodingStatus, listed.HasThumbnail, listed.OnlyForUploader));
    }

    [Fact]
    public async Task ThePreviewOfANewClip_IsStoredWithoutThePlace()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var sent = PrivacyPhotos.GpsJpeg();
        Assert.True(sent.AsSpan().IndexOf(ExifJpeg.GpsLatitudeBytes) >= 0);

        var info = await h.BetaVideoService.AddVideoAsync(boulder, Clip, "video/mp4", sent, "a.mp4");

        var stored = (await h.BetaVideoService.GetThumbnailAsync(info.Id))!.Data;
        Assert.True(stored.AsSpan().IndexOf(ExifJpeg.GpsLatitudeBytes) < 0);
    }

    private static async Task AssertGetsAsync(IBetaVideoService service, Guid boulder, Guid clip, string? token, bool expected)
    {
        var listed = token is null
            ? await service.GetVideosAsync(boulder)
            : await service.GetVideosByShareTokenAsync(boulder, token);
        var file = await service.GetVideoFileAsync(clip, token) is not null;
        var preview = await service.GetThumbnailAsync(clip, token) is not null;

        Assert.Equal((expected, expected, expected), (file, preview, listed.Any(v => v.Id == clip)));
    }

    private static BetaVideoService OnTablet(WallTestHarness h)
    {
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);
        return new BetaVideoService(
            h.DbContextFactory, h.CurrentUser, h.ActivityLog, h.BetaStorage, NullLogger<BetaVideoService>.Instance, kioskContext: tablet);
    }

    private static async Task<Guid> BoulderAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        return await VisitFixture.SeedBoulderAsync(h, h.WallId);
    }

    private static async Task<(Guid Boulder, Guid Clip)> SeedAsync(WallTestHarness h, string state)
    {
        var boulder = await BoulderAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Walls.FirstAsync(w => w.Id == h.WallId)).ShareToken = Token;
            await db.SaveChangesAsync();
        }

        var clip = await h.BetaVideoService.AddVideoAsync(boulder, Clip, "video/mp4", CaptureScenario.TinyJpeg(), "a.mp4");
        await ClipStates.PutAsync(h, clip.Id, state);
        return (boulder, clip.Id);
    }
}
