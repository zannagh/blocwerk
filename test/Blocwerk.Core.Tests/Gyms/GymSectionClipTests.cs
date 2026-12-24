// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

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
    [InlineData(ClipStates.Converted, false, null)]
    [InlineData(ClipStates.FailedButClean, false, "could not be converted")]
    [InlineData(ClipStates.RefusedReady, true, "where it was filmed")]
    [InlineData(ClipStates.RefusedFailed, true, "where it was filmed")]
    public async Task ItsUploader_IsToldWhyNobodyElseSeesTheClip(string state, bool onlyForUploader, string? reason)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var uploader = new ClimberKit(h, await GymSectionNamesTests.PersonAsync(h, "uploader", shares: true));
        var clip = await uploader.AddVideoAsync(w.BoulderId);
        await ClipStates.PutAsync(h, clip.Id, state);

        var listed = Assert.Single(await uploader.Videos.GetVideosAsync(w.BoulderId));

        Assert.Equal((true, onlyForUploader), (listed.HasThumbnail, listed.OnlyForUploader));
        var note = BetaClipNote.Of(listed);
        Assert.Equal(reason is null, note is null);
        if (reason is not null)
        {
            Assert.StartsWith("Only you can see this clip", note, StringComparison.Ordinal);
            Assert.Contains(reason, note, StringComparison.Ordinal);
            Assert.Contains("again", note, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ConvertingEveryClipAgain_HidesItMeanwhile_AndTellsNobodyTwice()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var uploader = new ClimberKit(h, await GymSectionNamesTests.PersonAsync(h, "uploader", shares: true));
        var stranger = new ClimberKit(h, await GymKit.AccountAsync(h, "stranger"));
        var push = Substitute.For<IPushNotificationService>();
        var clip = (await uploader.Videos.AddVideoAsync(w.BoulderId, OldClips.Bytes, "video/mp4", CaptureScenario.TinyJpeg(), "a.mp4")).Id;
        var normalizer = OldClips.Normalizer(h, new FakeTranscoder(), push);
        await normalizer.ProcessAsync(clip, default);
        Assert.Single(await stranger.Videos.GetVideosAsync(w.BoulderId));

        var admin = await GymKit.AccountAsync(h, "installation", appAdmin: true);
        Assert.Equal(1, await new ClimberKit(h, admin).Videos.RequestReencodeAsync(all: true));

        Assert.Empty(await stranger.Videos.GetVideosAsync(w.BoulderId));
        Assert.Null(await stranger.Videos.GetVideoFileAsync(clip));
        Assert.Single(await uploader.Videos.GetVideosAsync(w.BoulderId));

        await normalizer.ProcessAsync(clip, default);

        Assert.Single(await stranger.Videos.GetVideosAsync(w.BoulderId));
        Assert.NotNull(await stranger.Videos.GetVideoFileAsync(clip));
        await push.Received(1).NotifyBetaAsync(w.BoulderId, Arg.Any<Guid>(), converted: true);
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
