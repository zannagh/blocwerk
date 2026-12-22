// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A gym's section has no members: until a clip is converted and known to be clean it is its uploader's alone, for the people
/// who run the gym too. The list, the file, the preview and the ladder agree.
/// </summary>
public sealed class GymSectionCleanClipTests
{
    /// <summary>Uploaded, and not converted yet.</summary>
    private const string Waiting = "waiting";

    [Theory]
    [InlineData(ClipStates.Converted, true)]
    [InlineData(Waiting, false)]
    [InlineData(ClipStates.FailedButClean, false)]
    [InlineData(ClipStates.OldReady, false)]
    [InlineData(ClipStates.OldFailed, false)]
    [InlineData(ClipStates.RefusedFailed, false)]
    [InlineData(ClipStates.RefusedReady, false)]
    public async Task OthersGetAClip_OnlyOnceItIsConvertedAndClean(string state, bool others)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var uploader = new ClimberKit(h, await UploaderAsync(h));
        var clip = await ConvertedAsync(h, uploader, w.BoulderId);
        await PutAsync(h, clip, state);
        var ready = state is ClipStates.Converted or ClipStates.OldReady or ClipStates.RefusedReady;

        Assert.Equal((true, true, true, ready), await GetsAsync(uploader, w.BoulderId, clip));
        foreach (var who in new[] { await GymKit.AccountAsync(h, "stranger"), w.Moderator, w.Owner })
        {
            Assert.Equal((others, others, others, others), await GetsAsync(new ClimberKit(h, who), w.BoulderId, clip));
        }
    }

    /// <summary>The route by hash is for a wall's people and opens no section, so the list must not send anybody there.</summary>
    [Fact]
    public async Task TheListNamesAnAddressForThePreview_ThatOpens()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var user = await UploaderAsync(h);
        var clip = await ConvertedAsync(h, new ClimberKit(h, user), w.BoulderId);

        foreach (var who in new[] { user, await GymKit.AccountAsync(h, "stranger"), w.Moderator })
        {
            var kit = new ClimberKit(h, who);
            var listed = Assert.Single(await kit.Videos.GetVideosAsync(w.BoulderId));

            Assert.True(listed.HasThumbnail);
            Assert.Equal($"/api/beta-videos/{clip}/thumbnail", AssetUrls.VideoThumbnail(listed.WallId, listed.Id, listed.ThumbnailSha));
            Assert.NotNull(await kit.Videos.GetThumbnailAsync(clip));
        }
    }

    /// <summary>Somebody whose clips others may see in a section.</summary>
    internal static Task<User> UploaderAsync(WallTestHarness h) => GymSectionNamesTests.PersonAsync(h, "uploader", shares: true);

    /// <summary>A clip in a section with its file, its preview and its ladder.</summary>
    internal static async Task<Guid> ConvertedAsync(WallTestHarness h, ClimberKit uploader, Guid boulderId)
    {
        var clip = await uploader.Videos.AddVideoAsync(boulderId, OldClips.Bytes, "video/mp4", CaptureScenario.TinyJpeg(), "a.mp4");
        await OldClips.Normalizer(h, new FakeTranscoder()).ProcessAsync(clip.Id, default);
        Assert.True(Directory.Exists(h.BetaStorage.GetHlsDirectory(clip.Id)));
        return clip.Id;
    }

    private static async Task PutAsync(WallTestHarness h, Guid clip, string state)
    {
        if (state != Waiting)
        {
            await ClipStates.PutAsync(h, clip, state);
            return;
        }

        await using var db = h.CreateContext();
        await db.BetaVideos.Where(v => v.Id == clip).ExecuteUpdateAsync(s => s
            .SetProperty(v => v.EncodingStatus, BetaVideoEncodingStatus.Pending)
            .SetProperty(v => v.MetadataRemovedAt, (DateTimeOffset?)null));
    }

    private static async Task<(bool Listed, bool File, bool Preview, bool Ladder)> GetsAsync(ClimberKit who, Guid boulderId, Guid clip) =>
        ((await who.Videos.GetVideosAsync(boulderId)).Any(v => v.Id == clip),
            await who.Videos.GetVideoFileAsync(clip) is not null,
            await who.Videos.GetThumbnailAsync(clip) is not null,
            await who.Videos.GetHlsDirectoryAsync(clip) is not null);
}
