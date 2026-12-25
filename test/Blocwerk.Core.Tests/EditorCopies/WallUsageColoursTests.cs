// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HybridZoom;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The heat map's other look on the wall page, the colour on each hold: when it is offered, shown and painted.</summary>
public sealed class WallUsageColoursTests
{
    private const string Map = "Show how often each area is used";
    private const string Colour = "Colour each hold instead";

    private static readonly Guid Busy = EditorWall.Id(0xE1);
    private static readonly Guid Other = EditorWall.Id(0xE2);

    private readonly Calls calls = new();

    [Fact]
    public async Task TheButton_IsThereOnlyWhileTheMapIsOn()
    {
        await using var page = await OpenAsync(Counts(8, 2), onDemand: true);
        Assert.Null(page.Page.Button(Colour));

        await page.PressAsync(Map);
        Assert.NotNull(page.Page.Button(Colour));

        await page.PressAsync(Map);
        Assert.Null(page.Page.Button(Colour));
    }

    [Fact]
    public async Task WithoutTheHoldList_TheButtonIsNotThere()
    {
        await using var page = await OpenAsync(Counts(8, 2), onDemand: false);
        await page.PressAsync(Map);
        Assert.Null(page.Page.Button(Colour));
    }

    [Fact]
    public async Task ThePaintedLook_HasNoCloudAndNoNumbersButton_AndIsKept()
    {
        await using var page = await OpenAsync(Counts(8, 2), onDemand: true);
        await page.PressAsync(Map);
        await page.PressAsync(Colour);

        Assert.Contains("usage-colours", page.Page.Html);
        Assert.Contains("Boulders per hold", page.Page.Html);
        Assert.DoesNotContain("class=\"usage-heat\"", page.Page.Html);
        Assert.DoesNotContain("class=\"heat-numbers\"", page.Page.Html);
        Assert.Null(page.Page.Button("Show counts"));
        Assert.Equal(1, calls.Painted);

        await page.PressAsync(Map);
        await page.PressAsync(Map);
        Assert.Contains("usage-colours", page.Page.Html);
        Assert.Equal(2, calls.Painted);

        await page.PressAsync(Colour);
        Assert.DoesNotContain("usage-colours", page.Page.Html);
        Assert.Contains("class=\"usage-heat\"", page.Page.Html);
    }

    [Fact]
    public async Task NewCounts_ForAsManyHolds_AreSentAndPaintedAgain()
    {
        await using var page = await OpenAsync(Counts(8, 2), onDemand: true);
        await page.PressAsync(Map);
        await page.PressAsync(Colour);

        await page.GiveAsync("the same again", Given(Counts(8, 2), onDemand: true));
        Assert.Equal([8, 2], Assert.Single(calls.Lists).Select(i => i.Uses ?? -1));
        Assert.Equal(1, calls.Painted);

        await page.GiveAsync("a boulder more", Given(Counts(8, 3), onDemand: true));
        Assert.Equal([8, 3], calls.Lists[^1].Select(i => i.Uses ?? -1));
        Assert.Equal(2, calls.Painted);
    }

    private Task<PageCopy> OpenAsync(Dictionary<Guid, int> counts, bool onDemand) =>
        PageCopy.OpenAsync<MultiPanelViewer>(_ => Given(counts, onDemand), services =>
        {
            services.AddSingleton<IJSRuntime>(calls);
            services.AddSingleton(new HybridZoomOptions { Enabled = false });
        });

    private static Dictionary<Guid, int> Counts(int busy, int other) => new() { [Busy] = busy, [Other] = other };

    private static Dictionary<string, object?> Given(Dictionary<Guid, int> counts, bool onDemand) => new()
    {
        [nameof(MultiPanelViewer.WallId)] = EditorWall.Id(0xE0),
        [nameof(MultiPanelViewer.Panels)] = new List<WallPanelInfo> { new(EditorWall.Panel, 0, 0, true, false, 2, false) },
        [nameof(MultiPanelViewer.HoldsProvider)] = (Func<Guid, Task<IReadOnlyList<PanelHold>>>)(_ => Task.FromResult<IReadOnlyList<PanelHold>>(
        [
            new(Busy, 0.2, 0.2, 0.02, null, HoldCategory.Hand),
            new(Other, 0.6, 0.6, 0.02, null, HoldCategory.Hand),
        ])),
        [nameof(MultiPanelViewer.UsageCounts)] = counts,
        [nameof(MultiPanelViewer.OutlinesOnDemand)] = onDemand,
    };

    /// <summary>The browser, which keeps the hold lists it is given and counts the paintings.</summary>
    private sealed class Calls : IJSRuntime
    {
        public List<IReadOnlyList<HoldTapItem>> Lists { get; } = [];

        public int Painted { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (identifier == "bwHoldTap.setHolds")
            {
                Lists.Add((IReadOnlyList<HoldTapItem>)args![1]!);
            }
            else if (identifier == "bwUsageColours.show")
            {
                Painted++;
            }

            return new(default(TValue)!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }
}
