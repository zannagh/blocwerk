// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// The app's calls that answer a file: a clip and the pictures of a review. A wall's photos and its event stream are checked
/// where the tests start their server (<see cref="Public.PublicReadRoutePipelineTests"/>).
/// </summary>
public sealed class FileAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly byte[] Picture = [0xFF, 0xD8, 1];

    [Fact]
    public async Task AClip_ItsPoster_AndItsPlaylist_AreFiles()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var playlist = Path.Combine(Path.GetTempPath(), $"blocwerk-answers-{Guid.NewGuid():N}.m3u8");
        await File.WriteAllTextAsync(playlist, "#EXTM3U\n");
        var videos = Substitute.For<IBetaVideoService>();
        videos.GetVideoFileAsync(Id).Returns(new BetaVideoFile(null, [1, 2], "video/mp4", "clip.mp4", BetaVideoEncodingStatus.Ready));
        videos.GetThumbnailAsync(Id).Returns(new BetaVideoContent(Picture, "image/jpeg"));
        videos.GetHlsDirectoryAsync(Id).Returns("clip");
        var storage = Substitute.For<IBetaVideoStorage>();
        storage.ResolveHlsFile(Id, "master.m3u8").Returns(playlist);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(videos).AddSingleton(storage));

        try
        {
            await host.AnswersAsDescribedAsync("GET", $"/api/v1/beta-videos/{Id}");
            await host.AnswersAsDescribedAsync("GET", $"/api/v1/beta-videos/{Id}/thumbnail");
            await host.AnswersAsDescribedAsync("GET", $"/api/v1/beta-videos/{Id}/hls/master.m3u8");
        }
        finally
        {
            File.Delete(playlist);
        }
    }

    [Fact]
    public async Task AReviewsPictures_AreJpegs_AndAFindingWithoutA3DPictureIsEmpty()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var review = Substitute.For<IUpdateReviewService>();
        review.GetCropAsync(Id, "spot", CheckCropView.Old, Arg.Any<CancellationToken>()).Returns(Picture);
        var lookOver = Substitute.For<IWallLookOverService>();
        lookOver.GetCropAsync(h.WallId, Id, CheckCropView.Old, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Picture);
        lookOver.GetCropAsync(h.WallId, Id, CheckCropView.Model, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns((byte[]?)null);
        lookOver.HasFindingAsync(h.WallId, Id, Arg.Any<CancellationToken>()).Returns(true);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(review).AddSingleton(lookOver));

        await host.AnswersAsDescribedAsync("GET", $"/api/refreshes/{Id}/review/spot/old");
        await host.AnswersAsDescribedAsync("GET", $"/api/walls/{h.WallId}/look-over/findings/{Id}/old");
        await host.AnswersAsDescribedAsync("GET", $"/api/walls/{h.WallId}/look-over/findings/{Id}/model");
    }
}
