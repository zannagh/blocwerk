// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Which clips others see in a gym's section: what the list shows plays, and nothing else.</summary>
public sealed class GymSectionClipTests
{
    [Theory]
    [InlineData(BetaVideoEncodingStatus.Pending, false)]
    [InlineData(BetaVideoEncodingStatus.Processing, false)]
    [InlineData(BetaVideoEncodingStatus.Failed, false)]
    [InlineData(BetaVideoEncodingStatus.Ready, true)]
    public async Task AClipThatIsNotConverted_IsForWhoUploadedItAlone(BetaVideoEncodingStatus status, bool others)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var uploader = new ClimberKit(h, await GymSectionNamesTests.PersonAsync(h, "uploader", shares: true));
        var clip = await uploader.AddVideoAsync(w.BoulderId);
        await ClimberKit.ConvertedAsync(h, status);

        Assert.Single(await uploader.Videos.GetVideosAsync(w.BoulderId));
        Assert.NotNull(await uploader.Videos.GetThumbnailAsync(clip.Id));
        foreach (var who in new[] { await GymKit.AccountAsync(h, "stranger"), w.Moderator, w.Owner })
        {
            var kit = new ClimberKit(h, who);
            Assert.Equal(others ? 1 : 0, (await kit.Videos.GetVideosAsync(w.BoulderId)).Count);
            Assert.Equal(others, await kit.Videos.GetThumbnailAsync(clip.Id) is not null);
        }
    }

    [Theory]
    [InlineData(ClipStates.RefusedReady)]
    [InlineData(ClipStates.RefusedFailed)]
    public async Task AClipThatCannotBeCleaned_IsListedForItsUploader_WithItsPreviewAndTheNote(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var uploader = new ClimberKit(h, await GymSectionNamesTests.PersonAsync(h, "uploader", shares: true));
        var clip = await uploader.AddVideoAsync(w.BoulderId);
        await ClipStates.PutAsync(h, clip.Id, state);

        var listed = Assert.Single(await uploader.Videos.GetVideosAsync(w.BoulderId));

        Assert.Equal((true, true), (listed.HasThumbnail, listed.OnlyForUploader));
    }

    /// <summary>The route by hash is for a wall's people and opens no section, so the list must not send anybody there.</summary>
    [Fact]
    public async Task TheListNamesAnAddressForThePreview_ThatOpens()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymSectionNamesTests.PersonAsync(h, "uploader", shares: true);
        var clip = await new ClimberKit(h, user).AddVideoAsync(w.BoulderId);
        await ClimberKit.ConvertedAsync(h);

        foreach (var who in new[] { user, await GymKit.AccountAsync(h, "stranger"), w.Moderator })
        {
            var kit = new ClimberKit(h, who);
            var listed = Assert.Single(await kit.Videos.GetVideosAsync(w.BoulderId));

            Assert.True(listed.HasThumbnail);
            Assert.Equal($"/api/beta-videos/{clip.Id}/thumbnail", AssetUrls.VideoThumbnail(listed.WallId, listed.Id, listed.ThumbnailSha));
            Assert.NotNull(await kit.Videos.GetThumbnailAsync(clip.Id));
        }
    }

    [Theory]
    [InlineData("never shared")]
    [InlineData("suspended")]
    [InlineData("stopped sharing")]
    public async Task AClipOfWhoIsNotShown_DoesNotPlayEither(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await GymSectionNamesTests.PersonAsync(h, "uploader", shares: state == "suspended");
        var clip = await new ClimberKit(h, user).AddVideoAsync(w.BoulderId);
        await ClimberKit.ConvertedAsync(h);
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.SuspendedAt, state == "suspended" ? DateTimeOffset.UtcNow : null)
            .SetProperty(u => u.SharedInfoInGymsBefore, state == "stopped sharing"));

        var stranger = new ClimberKit(h, await GymKit.AccountAsync(h, "stranger"));

        Assert.Empty(await stranger.Videos.GetVideosAsync(w.BoulderId));
        Assert.Null(await stranger.Videos.GetThumbnailAsync(clip.Id));
        Assert.Null(await new ClimberKit(h, w.Moderator).Videos.GetThumbnailAsync(clip.Id));
    }
}
