// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The scan's line on the wall's page: its words, its spinner and its button.</summary>
public sealed class ScanStatusLineTests
{
    private static readonly Guid Scan = Guid.NewGuid();

    [Theory]
    [InlineData(ScanProgressStep.Received, true, "is uploaded and waits to be processed.", false, "Start processing")]
    [InlineData(ScanProgressStep.Queued, true, "Processing starts as soon as a computer is free…", true, null)]
    [InlineData(ScanProgressStep.Processing, false, "The 3D scan of this wall is being processed, about 40 min left…", true, null)]
    [InlineData(ScanProgressStep.ModelWaits, true, "The wall's 3D model is ready. Check it and confirm it.", false, null)]
    [InlineData(ScanProgressStep.ModelWaits, false, "waits for an admin to confirm it.", false, null)]
    [InlineData(ScanProgressStep.Importing, false, "Putting the photos on the wall and finding its holds…", true, null)]
    [InlineData(ScanProgressStep.ReviewWaits, false, "An admin checks them, then the wall opens.", false, null)]
    [InlineData(ScanProgressStep.Failed, true, "could not be used yet: it broke.", false, "Retry")]
    [InlineData(ScanProgressStep.UpdateFailed, true, "its photos and holds could not be put on the wall: it broke.", false, "Process again")]
    [InlineData(ScanProgressStep.UpdateFailed, false, "its photos and holds could not be put on the wall.", false, null)]
    [InlineData(ScanProgressStep.NotChecked, true, "Process the scan again to find them once more.", false, "Process again")]
    [InlineData(ScanProgressStep.NotChecked, false, "so they were discarded and the wall is still empty. An admin can process the scan again.", false, null)]
    [InlineData(ScanProgressStep.UpdateDiscarded, true, "The holds found by the 3D scan were discarded", false, "Process again")]
    [InlineData(ScanProgressStep.StartedAgain, true, "Process its 3D scan once more, or upload a new one.", false, "Process again")]
    [InlineData(ScanProgressStep.StartedAgain, false, "It waits for an admin to put a 3D scan on it.", false, null)]
    [InlineData(ScanProgressStep.ModelDropped, true, "The scan's 3D model was dropped. Retry brings it back, or scan the wall again.", false, "Retry")]
    [InlineData(ScanProgressStep.ModelDropped, false, "The scan's 3D model was dropped. An admin can bring it back.", false, null)]
    public async Task EachStep_HasItsWords_ItsSpinnerAndItsButton(ScanProgressStep step, bool admin, string words, bool busy, string? button)
    {
        var html = await RenderAsync(new ScanProgress(Scan, step, true, 2400, admin ? "it broke." : null, admin && button is not null), admin);

        Assert.Contains(words, html);
        Assert.Equal(busy, html.Contains("photo-status-spinner"));
        Assert.Equal(button is not null, html.Contains("<button"));
        Assert.Contains(button ?? string.Empty, html);
        Assert.Equal(admin && step == ScanProgressStep.UpdateFailed, html.Contains("/update\">Open the update</a>"));
        Assert.Contains(step is >= ScanProgressStep.Failed and not (ScanProgressStep.StartedAgain or ScanProgressStep.ModelDropped) ? "role=\"alert\"" : "role=\"status\"", html);
    }

    [Fact]
    public async Task AScanThatNoRetryCures_HasNoButton_AndSaysWhereToScan()
    {
        var html = await RenderAsync(new ScanProgress(Scan, ScanProgressStep.Failed, true, Reason: "it broke.", ScanAgain: true), admin: true);

        Assert.Contains("could not be used yet: it broke.", html);
        Assert.DoesNotContain("<button", html);
        Assert.Contains("records and uploads scans", html);
    }

    [Fact]
    public async Task RetryAfterAPhotoCouldNotBePlaced_OpensThePhotoChoicesBeforeStarting()
    {
        var scans = Substitute.For<IScanProgressService>();
        scans.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(
            new ScanProgress(Scan, ScanProgressStep.Failed, true, Reason: RunnerFailureWords.PhotoNotPlaced, CanStart: true));
        var processing = Substitute.For<IWallScanProcessService>();
        processing.GetInfoAsync(Arg.Any<Guid>(), Scan, Arg.Any<CancellationToken>()).Returns(
            new ScanProcessInfo(Scan, [new("photos/front.jpg", 0, 0)], false, false, null, null, null));
        await using var services = Services(scans, processing);
        await using var renderer = new LivePageRenderer(services);
        await renderer.OpenAsync<ScanStatusLine>(Parameters(true, () => { }));

        await renderer.FireAsync((await renderer.ReadAsync()).Button("Retry")!, "click", new MouseEventArgs());

        await processing.DidNotReceiveWithAnyArgs().StartAsync(default, default, default, default);
        Assert.Contains("photos/front.jpg", (await renderer.ReadAsync()).Html);
        Assert.NotNull((await renderer.ReadAsync()).Button("Start processing"));
    }

    [Fact]
    public async Task ARefusedRetry_ShowsTheRefusalAndKeepsTheScanLine()
    {
        const string refusal = "Another update of this wall is open. Finish or discard it first.";
        var scans = Substitute.For<IScanProgressService>();
        scans.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(
            new ScanProgress(Scan, ScanProgressStep.Failed, true, Reason: RunnerFailureWords.NoAnswer, CanStart: true));
        var processing = Substitute.For<IWallScanProcessService>();
        processing.StartAsync(Arg.Any<Guid>(), Scan, null, Arg.Any<CancellationToken>()).Returns(
            Task.FromException<Guid>(new ScanUploadException(ScanUploadException.Conflict, refusal)));
        await using var services = Services(scans, processing);
        await using var renderer = new LivePageRenderer(services);
        await renderer.OpenAsync<ScanStatusLine>(Parameters(true, () => { }));

        await renderer.FireAsync((await renderer.ReadAsync()).Button("Retry")!, "click", new MouseEventArgs());

        var page = await renderer.ReadAsync();
        Assert.Contains($"<p class=\"error-msg\" role=\"alert\">{refusal}</p>", page.Html);
        Assert.Contains($"could not be used yet: {RunnerFailureWords.NoAnswer}.", page.Html);
        var retry = Assert.IsType<LiveElement>(page.Button("Retry"));
        Assert.False(retry.Attributes.ContainsKey("disabled"));
    }

    [Theory]
    [InlineData(ScanProgressStep.Received)]
    [InlineData(ScanProgressStep.Failed)]
    [InlineData(ScanProgressStep.UpdateFailed)]
    [InlineData(ScanProgressStep.NotChecked)]
    [InlineData(ScanProgressStep.UpdateDiscarded)]
    [InlineData(ScanProgressStep.StartedAgain)]
    [InlineData(ScanProgressStep.ModelDropped)]
    public async Task AScanWhoseRawFilesAreGone_SaysSo_AndNamesNoButton(ScanProgressStep step)
    {
        var html = await RenderAsync(
            new ScanProgress(Scan, step, true, Reason: WallScanProcessService.RawGoneRefusal, ScanAgain: true), admin: true);

        Assert.Contains("cannot be processed again. " + WallScanProcessService.RawGoneRefusal, html);
        Assert.DoesNotContain("Retry", html);
        Assert.DoesNotContain("<button", html);
        Assert.DoesNotContain("Process", html);
    }

    [Fact]
    public async Task AMember_SeesThatItFailed_WithoutTheReasonAndTheButton()
    {
        var html = await RenderAsync(new ScanProgress(Scan, ScanProgressStep.Failed, true), admin: false);

        Assert.Contains("The 3D scan of this wall could not be used yet.", html);
        Assert.DoesNotContain("<button", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NothingIsShown_WithoutAScan_OrWhereTheAdminsOwnBannerAsks(bool withoutScan)
    {
        var html = await RenderAsync(withoutScan ? null : new ScanProgress(Scan, ScanProgressStep.ReviewWaits, true), admin: true);

        Assert.Empty(html.Trim());
    }

    [Theory]
    [InlineData(ScanProgressStep.Processing, true)]
    [InlineData(ScanProgressStep.ReviewWaits, true)]
    [InlineData(ScanProgressStep.UpdateFailed, false)]
    public async Task ThePageKnowsWhetherAScanIsOnItsWay_SoItAsksForNoPhotoThen(ScanProgressStep step, bool told)
    {
        bool? underWay = null;

        await RenderAsync(new ScanProgress(Scan, step, true), admin: true, on => underWay = on);

        Assert.Equal(told ? true : null, underWay);
    }

    [Fact]
    public async Task WhenTheHoldsAreFound_ThePageIsToldOnce()
    {
        ScanStatusLine.Every = TimeSpan.FromMilliseconds(20);
        try
        {
            var service = Substitute.For<IScanProgressService>();
            var step = ScanProgressStep.Importing;
            service.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => new ScanProgress(Scan, step, true));
            var told = 0;
            var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var services = Services(service);
            await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
            await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<ScanStatusLine>(Parameters(true, () =>
            {
                told++;
                first.TrySetResult();
            })));
            Assert.Equal(0, told);

            step = ScanProgressStep.ReviewWaits;
            await first.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var asked = service.ReceivedCalls().Count();
            while (service.ReceivedCalls().Count() < asked + 3)
            {
                await Task.Delay(20);
            }

            Assert.Equal(1, told);
        }
        finally
        {
            ScanStatusLine.Every = TimeSpan.FromSeconds(10);
        }
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 0)]
    public async Task AScanThatWentLiveBeforeTheLinesFirstLook_RefreshesThePageThatStillShowsTheEmptyWall(int loaded, int now, int refreshes)
    {
        var service = Substitute.For<IScanProgressService>();
        service.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ScanProgress?)null);
        service.GenerationAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(now);
        var told = 0;
        await using var services = Services(service);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<ScanStatusLine>(Parameters(true, () => told++, generation: loaded)));

        Assert.Equal(refreshes, told);
    }

    private static async Task<string> RenderAsync(ScanProgress? scan, bool admin, Action<bool>? underWay = null)
    {
        var service = Substitute.For<IScanProgressService>();
        service.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(scan);
        await using var services = Services(service);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            WebUtility.HtmlDecode((await renderer.RenderComponentAsync<ScanStatusLine>(Parameters(admin, () => { }, underWay))).ToHtmlString()));
    }

    private static ServiceProvider Services(IScanProgressService service, IWallScanProcessService? processing = null) =>
        new ServiceCollection().AddLogging().AddSingleton(service).AddSingleton(processing ?? Substitute.For<IWallScanProcessService>()).BuildServiceProvider();

    private static ParameterView Parameters(bool admin, Action finished, Action<bool>? underWay = null, int generation = 0) => ParameterView.FromDictionary(new Dictionary<string, object?>
    {
        [nameof(ScanStatusLine.WallId)] = Guid.NewGuid(),
        [nameof(ScanStatusLine.Admin)] = admin,
        [nameof(ScanStatusLine.Generation)] = generation,
        [nameof(ScanStatusLine.OnFinished)] = EventCallback.Factory.Create(new object(), finished),
        [nameof(ScanStatusLine.OnUnderWay)] = EventCallback.Factory.Create<bool>(new object(), underWay ?? (_ => { })),
    });
}
