// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HybridZoom;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Which holds the wall page sends for its heat map and the numbers on it, and when it sends them again.</summary>
public sealed class WallHeatNumbersTests
{
    private static readonly Guid Busy = EditorWall.Id(0xE1);
    private static readonly Guid Other = EditorWall.Id(0xE2);
    private static readonly Guid NotFound = EditorWall.Id(0xE3);

    private readonly HeatCalls calls = new();

    [Fact]
    public async Task NewCounts_AreSentAgain_AlsoWithTheSameMaximum()
    {
        await using var page = await OpenAsync(Counts(8, 2));
        Assert.Equal([8, 2], Assert.Single(calls.Sent).Select(p => p.C));

        await page.GiveAsync("the same again", Given(Counts(8, 2)));
        Assert.Single(calls.Sent);

        await page.GiveAsync("a boulder more", Given(Counts(8, 3)));
        Assert.Equal([8, 3], calls.Sent[^1].Select(p => p.C));
        Assert.Equal(2, calls.Sent.Count);
    }

    [Fact]
    public async Task AHoldTheUpdateDidNotFind_HasANumberOnlyWhileItIsShown()
    {
        await using var page = await OpenAsync(Counts(8, 2, notFound: 5));
        Assert.Equal([8, 2], calls.Sent[^1].Select(p => p.C));

        await page.GiveAsync("shown", Given(Counts(8, 2, notFound: 5), shown: true));
        Assert.Equal([8, 2, 5], calls.Sent[^1].Select(p => p.C));

        await page.GiveAsync("hidden", Given(Counts(8, 2, notFound: 5)));
        Assert.Equal([8, 2], calls.Sent[^1].Select(p => p.C));
    }

    private async Task<PageCopy> OpenAsync(Dictionary<Guid, int> counts)
    {
        var page = await PageCopy.OpenAsync<MultiPanelViewer>(_ => Given(counts), services =>
        {
            services.AddSingleton<IJSRuntime>(calls);
            services.AddSingleton(new HybridZoomOptions { Enabled = false });
        });
        await page.PressAsync("Show how often each area is used");
        return page;
    }

    private static Dictionary<Guid, int> Counts(int busy, int other, int notFound = 0) => new() { [Busy] = busy, [Other] = other, [NotFound] = notFound };

    private static Dictionary<string, object?> Given(Dictionary<Guid, int> counts, bool shown = false) => new()
    {
        [nameof(MultiPanelViewer.WallId)] = EditorWall.Id(0xE0),
        [nameof(MultiPanelViewer.Panels)] = new List<WallPanelInfo> { new(EditorWall.Panel, 0, 0, true, false, 2, false) },
        [nameof(MultiPanelViewer.HoldsProvider)] = (Func<Guid, Task<IReadOnlyList<PanelHold>>>)(_ => Task.FromResult<IReadOnlyList<PanelHold>>(
        [
            new(Busy, 0.2, 0.2, 0.02, null, HoldCategory.Hand),
            new(Other, 0.6, 0.6, 0.02, null, HoldCategory.Hand),
            new(NotFound, 0.8, 0.8, 0.02, null, HoldCategory.Hand, Kept: true),
        ])),
        [nameof(MultiPanelViewer.UsageCounts)] = counts,
        [nameof(MultiPanelViewer.ShowKeptHolds)] = shown,
    };

    /// <summary>The browser, which keeps the points of each heat map it is given.</summary>
    private sealed class HeatCalls : IJSRuntime
    {
        public List<IReadOnlyList<WallHeatPoint>> Sent { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (identifier == "bwHeat.render")
            {
                Sent.Add((IReadOnlyList<WallHeatPoint>)args![1]!);
            }

            return new(default(TValue)!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }
}
