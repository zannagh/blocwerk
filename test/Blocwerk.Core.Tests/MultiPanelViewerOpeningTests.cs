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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The panel viewer's first panel: its photo appears together with its hold overlay, not a render before it, and a
/// hold read that fails or stalls still shows the photo, without the overlay.
/// </summary>
public class MultiPanelViewerOpeningTests
{
    private static readonly WallPanelInfo Panel = new(Guid.NewGuid(), 0, 0, true, false, 1, false);

    [Fact]
    public async Task ThePhoto_WaitsForItsHolds_AndAppearsWithThem()
    {
        var holds = new TaskCompletionSource<IReadOnlyList<PanelHold>>();
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var root = await renderer.Dispatcher.InvokeAsync(() => renderer.BeginRenderingComponent<MultiPanelViewer>(Parameters(_ => holds.Task)));
        var waiting = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);

        Assert.DoesNotContain("wall-photo", waiting);
        Assert.DoesNotContain("No panels to show", waiting);

        holds.SetResult([new PanelHold(Guid.NewGuid(), 0.5, 0.5, 0.05, null, HoldCategory.Hand)]);
        await root.QuiescenceTask;
        var shown = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);

        Assert.Contains("wall-photo", shown);
        Assert.NotEmpty(OverlayContent(shown));
    }

    [Fact]
    public async Task AFailedHoldRead_ShowsThePhotoWithoutOverlay()
    {
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<MultiPanelViewer>(
                Parameters(_ => Task.FromException<IReadOnlyList<PanelHold>>(new InvalidOperationException("down"))))).ToHtmlString());

        Assert.Contains("wall-photo", html);
        Assert.Empty(OverlayContent(html));
    }

    [Fact]
    public async Task AStalledHoldRead_ShowsThePhotoAfterTheWait()
    {
        var never = new TaskCompletionSource<IReadOnlyList<PanelHold>>();
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var root = await renderer.Dispatcher.InvokeAsync(() => renderer.BeginRenderingComponent<MultiPanelViewer>(Parameters(_ => never.Task)));
        var html = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!html.Contains("wall-photo") && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
            html = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);
        }

        Assert.Contains("wall-photo", html);
        Assert.Empty(OverlayContent(html));
    }

    private static ParameterView Parameters(Func<Guid, Task<IReadOnlyList<PanelHold>>> provider) => ParameterView.FromDictionary(
        new Dictionary<string, object?>
        {
            [nameof(MultiPanelViewer.WallId)] = Guid.NewGuid(),
            [nameof(MultiPanelViewer.Panels)] = (IReadOnlyList<WallPanelInfo>)[Panel],
            [nameof(MultiPanelViewer.HoldsProvider)] = provider,
        });

    private static ServiceProvider Services() => new ServiceCollection()
        .AddLogging()
        .AddSingleton(Substitute.For<IJSRuntime>())
        .AddSingleton(new HybridZoomOptions())
        .AddSingleton(Substitute.For<IScanViewService>())
        .BuildServiceProvider();

    private static string OverlayContent(string html) =>
        Regex.Match(html, "<svg class=\"hold-overlay\"[^>]*>(.*?)</svg>", RegexOptions.Singleline).Groups[1].Value.Trim();
}
