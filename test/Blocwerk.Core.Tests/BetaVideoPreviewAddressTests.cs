// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>The address a page builds for a clip's preview from the list opens for whoever got that list.</summary>
public sealed class BetaVideoPreviewAddressTests
{
    [Fact]
    public async Task ANewUpload_ShowsItsUploaderThePreview_BeforeItIsConverted()
    {
        using var h = new WallTestHarness();
        var boulder = await OldClips.BoulderAsync(h);

        var added = await h.BetaVideoService.AddVideoAsync(boulder, OldClips.Bytes, "video/mp4", CaptureScenario.TinyJpeg(), "new.mp4");

        await AssertOpensAsync(h, added, byHash: false);
        await AssertOpensAsync(h, Assert.Single(await h.BetaVideoService.GetVideosAsync(boulder)), byHash: false);
    }

    [Theory]
    [InlineData(ClipStates.Converted, true)]
    [InlineData(ClipStates.FailedButClean, true)]
    [InlineData(ClipStates.OldReady, true)]
    [InlineData(ClipStates.RefusedReady, false)]
    [InlineData(ClipStates.RefusedFailed, false)]
    public async Task TheUploadersList_NamesAnAddressThatOpens(string state, bool byHash)
    {
        using var h = new WallTestHarness();
        var boulder = await OldClips.BoulderAsync(h);
        var clip = await OldClips.AddAsync(h, boulder);
        await ClipStates.PutAsync(h, clip, state);

        await AssertOpensAsync(h, Assert.Single(await h.BetaVideoService.GetVideosAsync(boulder)), byHash);
    }

    private static async Task AssertOpensAsync(WallTestHarness h, BetaVideoInfo clip, bool byHash)
    {
        Assert.True(clip.HasThumbnail);
        var address = AssetUrls.VideoThumbnail(clip.WallId, clip.Id, clip.ThumbnailSha);
        Assert.Equal(byHash, !address.StartsWith("/api/beta-videos/", StringComparison.Ordinal));
        if (!byHash)
        {
            Assert.NotNull(await h.BetaVideoService.GetThumbnailAsync(clip.Id));
            return;
        }

        await using var db = h.CreateContext();
        var sha = Convert.FromHexString(clip.ThumbnailSha!);
        Assert.NotNull(await AssetBlobLookups.VideoThumbnailAsync(db, clip.WallId, sha, AssetAccess.Member, ownDevice: true, default));
    }
}
