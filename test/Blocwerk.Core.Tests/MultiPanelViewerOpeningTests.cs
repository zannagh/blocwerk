// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HybridZoom;
using Blocwerk.Core.Services.ScanView;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The panel viewer's first panel: its photo appears together with its hold overlay, not a render before it, and a
/// hold read that fails, is cancelled or stalls still shows the photo, without the overlay.
/// </summary>
public class MultiPanelViewerOpeningTests
{
    private static readonly WallPanelInfo Panel = new(Guid.NewGuid(), 0, 0, true, false, 1, false);

    [Fact]
    public async Task MountedViewerReloadsTheVisiblePanelAfterDetection()
    {
        var viewer = new MultiPanelViewer();
        var activator = Substitute.For<IComponentActivator>();
        activator.CreateInstance(Arg.Any<Type>()).Returns(call =>
            call.Arg<Type>() == typeof(MultiPanelViewer) ? viewer : (IComponent)Activator.CreateInstance(call.Arg<Type>())!);
        await using var services = Services(Substitute.For<IScanViewService>(), activator: activator);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var ready = false;
        var root = await BeginAsync<MultiPanelViewer>(renderer,
            Parameters(_ => Task.FromResult<IReadOnlyList<PanelHold>>(ready ? [Hold()] : [])));
        await root.QuiescenceTask;
        Assert.Empty(OverlayContent(await HtmlAsync(renderer, root)));
        ready = true;
        await renderer.Dispatcher.InvokeAsync(() => viewer.SetParametersAsync(
            ParameterView.FromDictionary(new Dictionary<string, object?> { ["OverlayVersion"] = 1 })));
        Assert.NotEmpty(OverlayContent(await HtmlAsync(renderer, root)));
    }

    [Fact]
    public async Task HoldsReadAgain_AreDrawn_WithoutWaitingForTheScan()
    {
        var viewer = new MultiPanelViewer();
        var activator = Substitute.For<IComponentActivator>();
        activator.CreateInstance(Arg.Any<Type>()).Returns(call =>
            call.Arg<Type>() == typeof(MultiPanelViewer) ? viewer : (IComponent)Activator.CreateInstance(call.Arg<Type>())!);
        var scans = Substitute.For<IScanViewService>();
        await using var services = Services(scans, activator: activator);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var again = new TaskCompletionSource<IReadOnlyList<PanelHold>>();
        var opened = false;
        var root = await BeginAsync<MultiPanelViewer>(
            renderer, Parameters(_ => opened ? again.Task : Task.FromResult<IReadOnlyList<PanelHold>>([])));
        await root.QuiescenceTask;
        opened = true;
        var scan = new TaskCompletionSource<ScanViewDocument?>();
        scans.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(scan.Task);

        var reload = renderer.Dispatcher.InvokeAsync(() => viewer.SetParametersAsync(
            ParameterView.FromDictionary(new Dictionary<string, object?> { ["OverlayVersion"] = 1 })));
        again.SetResult([Hold()]);
        for (var i = 0; i < 250 && OverlayContent(await HtmlAsync(renderer, root)).Length == 0; i++)
        {
            await Task.Delay(20);
        }

        Assert.NotEmpty(OverlayContent(await HtmlAsync(renderer, root)));
        Assert.False(reload.IsCompleted);
        scan.SetResult(null);
        await reload;
    }

    [Fact]
    public async Task ThePhoto_WaitsForItsHolds_AndAppearsWithThem()
    {
        var holds = new TaskCompletionSource<IReadOnlyList<PanelHold>>();
        await using var services = Services(Substitute.For<IScanViewService>());
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var root = await BeginAsync<MultiPanelViewer>(renderer, Parameters(_ => holds.Task));
        var waiting = await HtmlAsync(renderer, root);

        Assert.DoesNotContain("wall-photo", waiting);
        Assert.DoesNotContain("No panels to show", waiting);

        holds.SetResult([Hold()]);
        await root.QuiescenceTask;
        var shown = await HtmlAsync(renderer, root);

        Assert.Contains("wall-photo", shown);
        Assert.NotEmpty(OverlayContent(shown));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhileItWaits_OnlyTheBouldersPageKeepsThePhotosPlace(bool boulderPage)
    {
        var holds = new TaskCompletionSource<IReadOnlyList<PanelHold>>();
        await using var services = Services(Substitute.For<IScanViewService>());
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = Parameters(_ => holds.Task).ToDictionary().ToDictionary(p => p.Key, p => p.Value);
        parameters[nameof(MultiPanelViewer.LensOverlay)] = boulderPage;

        var root = await BeginAsync<MultiPanelViewer>(renderer, ParameterView.FromDictionary(parameters));

        Assert.Equal(boulderPage, (await HtmlAsync(renderer, root)).Contains("photo-viewport photo-section"));
        holds.SetResult([Hold()]);
        await root.QuiescenceTask;
    }

    [Fact]
    public async Task AFailedHoldRead_ShowsThePhotoWithoutOverlay()
    {
        var html = await RenderAsync(_ => Task.FromException<IReadOnlyList<PanelHold>>(new InvalidOperationException("down")));

        Assert.Contains("wall-photo", html);
        Assert.Empty(OverlayContent(html));
    }

    [Fact]
    public async Task ACancelledHoldRead_ShowsThePhotoWithoutOverlay_AndLogsOnlyAtDebug()
    {
        var logger = new CapturingLogger<MultiPanelViewer>();

        var html = await RenderAsync(_ => Task.FromCanceled<IReadOnlyList<PanelHold>>(new CancellationToken(true)), logger);

        Assert.Contains("wall-photo", html);
        Assert.Empty(OverlayContent(html));
        Assert.Equal(LogLevel.Debug, Assert.Single(logger.Lines).Level);
    }

    [Fact]
    public async Task PresetHolds_ShowThePhotoWithItsOverlayAtOnce_AndTheScanZoomWhenItArrives()
    {
        var scan = new TaskCompletionSource<ScanViewDocument?>();
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(scan.Task);
        await using var services = Services(scans);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var asked = false;
        var preset = new Dictionary<Guid, IReadOnlyList<PanelHold>> { [Panel.Id] = [Hold()] };
        var parameters = Parameters(
            _ =>
            {
                asked = true;
                return Task.FromResult<IReadOnlyList<PanelHold>>([]);
            },
            preset);

        var root = await BeginAsync<MultiPanelViewer>(renderer, parameters);
        var html = await HtmlAsync(renderer, root);

        Assert.Contains("wall-photo", html);
        Assert.NotEmpty(OverlayContent(html));
        Assert.DoesNotContain("scan-zoom-layer", html);

        scan.SetResult(new ScanViewDocument(1, Guid.NewGuid(), [ScanPanel()], null));
        await root.QuiescenceTask;
        var after = await HtmlAsync(renderer, root);

        Assert.Contains("scan-zoom-layer", after);
        Assert.NotEmpty(OverlayContent(after));
        Assert.False(asked);
    }

    [Fact]
    public async Task AStalledHoldRead_ShowsThePhotoAfterTheWait_AndTheOverlayWhenTheHoldsArrive()
    {
        var holds = new TaskCompletionSource<IReadOnlyList<PanelHold>>();
        await using var services = Services(Substitute.For<IScanViewService>());
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var root = await BeginAsync<QuickOpeningViewer>(renderer, Parameters(_ => holds.Task));
        var html = await UntilAsync(renderer, root, "wall-photo");

        Assert.Contains("wall-photo", html);
        Assert.Empty(OverlayContent(html));

        holds.SetResult([Hold()]);
        await root.QuiescenceTask;

        Assert.NotEmpty(OverlayContent(await HtmlAsync(renderer, root)));
    }

    [Fact]
    public async Task AStalledScanRead_AddsTheScanZoomWhenItArrives()
    {
        var scan = new TaskCompletionSource<ScanViewDocument?>();
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(scan.Task);
        await using var services = Services(scans);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var root = await BeginAsync<QuickOpeningViewer>(renderer, Parameters(_ => Task.FromResult<IReadOnlyList<PanelHold>>([Hold()])));
        var html = await UntilAsync(renderer, root, "wall-photo");

        Assert.NotEmpty(OverlayContent(html));
        Assert.DoesNotContain("scan-zoom-layer", html);

        scan.SetResult(new ScanViewDocument(1, Guid.NewGuid(), [ScanPanel()], null));
        await root.QuiescenceTask;

        Assert.Contains("scan-zoom-layer", await HtmlAsync(renderer, root));
    }

    [Fact]
    public async Task AWallWithoutLivePanels_SaysSo()
    {
        await using var services = Services(Substitute.For<IScanViewService>());
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(MultiPanelViewer.WallId)] = Guid.NewGuid(),
            [nameof(MultiPanelViewer.Panels)] = (IReadOnlyList<WallPanelInfo>)[],
        });

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<MultiPanelViewer>(parameters)).ToHtmlString());

        Assert.Contains("No panels to show", html);
    }

    private static async Task<string> RenderAsync(
        Func<Guid, Task<IReadOnlyList<PanelHold>>> provider,
        ILogger<MultiPanelViewer>? logger = null)
    {
        await using var services = Services(Substitute.For<IScanViewService>(), logger);
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<MultiPanelViewer>(Parameters(provider))).ToHtmlString());
    }

    private static Task<HtmlRootComponent> BeginAsync<TViewer>(HtmlRenderer renderer, ParameterView parameters)
        where TViewer : IComponent =>
        renderer.Dispatcher.InvokeAsync(() => renderer.BeginRenderingComponent<TViewer>(parameters));

    private static Task<string> HtmlAsync(HtmlRenderer renderer, HtmlRootComponent root) =>
        renderer.Dispatcher.InvokeAsync(root.ToHtmlString);

    private static async Task<string> UntilAsync(HtmlRenderer renderer, HtmlRootComponent root, string marker)
    {
        var html = await HtmlAsync(renderer, root);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!html.Contains(marker) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
            html = await HtmlAsync(renderer, root);
        }

        return html;
    }

    private static ParameterView Parameters(
        Func<Guid, Task<IReadOnlyList<PanelHold>>> provider,
        IReadOnlyDictionary<Guid, IReadOnlyList<PanelHold>>? preset = null) => ParameterView.FromDictionary(
        new Dictionary<string, object?>
        {
            [nameof(MultiPanelViewer.WallId)] = Guid.NewGuid(),
            [nameof(MultiPanelViewer.Panels)] = (IReadOnlyList<WallPanelInfo>)[Panel],
            [nameof(MultiPanelViewer.HoldsProvider)] = provider,
            [nameof(MultiPanelViewer.HoldsByPanel)] = preset,
        });

    private static ServiceProvider Services(IScanViewService scans, ILogger<MultiPanelViewer>? logger = null, IComponentActivator? activator = null)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(Substitute.For<IJSRuntime>())
            .AddSingleton(new HybridZoomOptions())
            .AddSingleton(scans);
        if (activator != null)
        {
            services.AddSingleton(activator);
        }

        if (logger is not null)
        {
            services.AddSingleton(logger);
        }

        return services.BuildServiceProvider();
    }

    private static PanelHold Hold() => new(Guid.NewGuid(), 0.5, 0.5, 0.05, null, HoldCategory.Hand);

    private static ScanViewPanel ScanPanel() => new(
        Panel.Id, "ab", 100, 100, 256, [1, 2], new Dictionary<string, IReadOnlyDictionary<string, string>>(), null);

    private static string OverlayContent(string html) =>
        Regex.Match(html, "<svg class=\"hold-overlay\"[^>]*>(.*?)</svg>", RegexOptions.Singleline).Groups[1].Value.Trim();
}
