// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The clips and the variants are in the live page's first drawing: what comes later moves everything below it.</summary>
public sealed class BoulderPageFirstDrawingClipsTests
{
    private const string Clip = "Beta by Nadia";
    private const string Variant = "Without the arete";

    [Fact]
    public async Task ClipsAndVariants_AreInTheFirstDrawing_WhileTheStripStillReadsForItself()
    {
        var again = new TaskCompletionSource<List<BetaVideoInfo>>();
        await using var page = await LiveBoulderPage.OpenAsync(p =>
        {
            p.Videos.GetVideosAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(Clips()), _ => again.Task);
            p.Boulders.GetVariantsAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(Family()), _ => new TaskCompletionSource<IReadOnlyList<BoulderVariantView>>().Task);
        }, untilQuiet: false);

        var first = await page.UntilAsync(html => html.Contains("beta-section", StringComparison.Ordinal));
        Assert.Contains(Clip, first, StringComparison.Ordinal);
        Assert.Contains(Variant, first, StringComparison.Ordinal);

        // The strip reads again through its feed; the family has none and is read once.
        await page.Videos.ReceivedWithAnyArgs(2).GetVideosAsync(default);
        await page.Boulders.ReceivedWithAnyArgs(1).GetVariantsAsync(default);
        again.SetResult([]);
        await page.UntilAsync(html => !html.Contains(Clip, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClipsAndVariantsThatNeverAnswer_DoNotHoldUpThePage()
    {
        await using var page = await LiveBoulderPage.OpenAsync(p =>
        {
            p.Videos.GetVideosAsync(default).ReturnsForAnyArgs(new TaskCompletionSource<List<BetaVideoInfo>>().Task);
            p.Boulders.GetVariantsAsync(default).ReturnsForAnyArgs(new TaskCompletionSource<IReadOnlyList<BoulderVariantView>>().Task);
        }, untilQuiet: false);

        await page.UntilAsync(html => html.Contains(page.Name, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClipsThatCannotBeRead_SayItInTheirStrip_AndThePageIsThere()
    {
        await using var page = await LiveBoulderPage.OpenAsync(p =>
            p.Videos.GetVideosAsync(default).ReturnsForAnyArgs(Task.FromException<List<BetaVideoInfo>>(new TimeoutException("no answer"))));

        var html = await page.HtmlAsync();
        Assert.Contains(page.Name, html, StringComparison.Ordinal);
        Assert.Contains("Beta videos could not be loaded", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStripMadeAnew_DoesNotShowAClipDeletedMeanwhile()
    {
        const string update = "This wall is currently being updated";
        await using var page = await LiveBoulderPage.OpenAsync(p => p.Videos.GetVideosAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(Clips())));
        Assert.Contains(Clip, await page.HtmlAsync(), StringComparison.Ordinal);
        page.Updating = true;
        page.Changed();
        await page.UntilAsync(html => html.Contains(update, StringComparison.Ordinal));
        page.Videos.GetVideosAsync(default).ReturnsForAnyArgs(new TaskCompletionSource<List<BetaVideoInfo>>().Task);

        page.Updating = false;
        page.Changed();

        var html = await page.UntilAsync(html => html.Contains("beta-section", StringComparison.Ordinal));
        Assert.DoesNotContain(Clip, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, null, 0, 0)]
    [InlineData(true, "token", 0, 1)]
    [InlineData(false, null, 1, 0)]
    [InlineData(false, "token", 1, 1)]
    public async Task WhoReadsWhichList(bool anonymous, string? token, int own, int shared)
    {
        var service = Substitute.For<IBetaVideoService>();
        service.GetVideosAsync(default).ReturnsForAnyArgs([]);
        service.GetVideosByShareTokenAsync(default, default!).ReturnsForAnyArgs(Clips());

        var read = await Blocwerk.Web.Components.Shared.BetaVideosRead.ForViewerAsync(service, Guid.NewGuid(), token, anonymous);

        Assert.Equal(shared, read.Count);
        await service.ReceivedWithAnyArgs(own).GetVideosAsync(default);
        await service.ReceivedWithAnyArgs(shared).GetVideosByShareTokenAsync(default, default!);
    }

    [Fact]
    public async Task AMembersOwnList_IsNotReplacedByTheLinks()
    {
        var service = Substitute.For<IBetaVideoService>();
        service.GetVideosAsync(default).ReturnsForAnyArgs(Clips());

        Assert.Single(await Blocwerk.Web.Components.Shared.BetaVideosRead.ForViewerAsync(service, Guid.NewGuid(), "token", isAnonymous: false));
        await service.DidNotReceiveWithAnyArgs().GetVideosByShareTokenAsync(default, default!);
    }

    private static List<BetaVideoInfo> Clips() =>
        [new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Nadia", DateTimeOffset.UtcNow, "video/mp4", 1, false, false, BetaVideoEncodingStatus.Ready)];

    private static IReadOnlyList<BoulderVariantView> Family() => [new(Guid.NewGuid(), Variant, "6B", false, false)];
}
