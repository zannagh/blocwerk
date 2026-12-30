// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Core.Tests.WallTraining;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using LiveView = Blocwerk.Web.Components.Shared.Live.LiveRecognition;

namespace Blocwerk.Core.Tests.LiveRecognition;

/// <summary>The website's live view of a recognition: when it stands on the page, and what the browser is told.</summary>
public sealed class LiveViewTests : IAsyncDisposable
{
    private static readonly byte[] Photo = HoldColorTestPhoto.BuildJpeg((0.5, 0.5, 0.1, HoldColorTestPhoto.Red));

    private readonly Guid wall = Guid.NewGuid();
    private readonly RecognitionPreviews previews = new();
    private readonly LiveViewBrowser browser = new();
    private readonly ConcurrentQueue<bool> shown = new();
    private readonly ServiceProvider services;
    private readonly LivePageRenderer page;

    static LiveViewTests() => LiveView.Every = TimeSpan.FromMilliseconds(20);

    public LiveViewTests()
    {
        services = new ServiceCollection().AddLogging().AddSingleton(previews).AddSingleton<IJSRuntime>(browser).BuildServiceProvider();
        page = new LivePageRenderer(services);
    }

    public async ValueTask DisposeAsync()
    {
        await page.DisposeAsync();
        await services.DisposeAsync();
    }

    [Fact]
    public async Task ThePlainLine_GivesWayToThePhoto_AndTheEndBringsTheButtons()
    {
        await OpenAsync();
        Assert.Contains("plain line", await HtmlAsync());

        using var run = previews.Begin(wall);
        await UntilAsync(async () => (await HtmlAsync()).Contains("/photo.jpg", StringComparison.Ordinal));
        Assert.DoesNotContain("plain line", await HtmlAsync());

        run.Detected([Hold(0.5), Hold(0.2)], Photo);
        await UntilAsync(() => browser.Updates.Any(u => u.Holds.Count == 2));
        run.Outlined([1], [TrainingLabelSamples.Outline(0.2, 0.2)]);
        await UntilAsync(() => browser.Updates[^1].Holds.Count == 1);
        var part = Assert.Single(browser.Updates[^1].Holds);
        Assert.Equal((1, true, 8), (part.Id, part.T, part.S!.Count));

        run.Saving();
        run.Done();
        await UntilAsync(() => browser.Updates[^1].Stage == "Done");
        Assert.DoesNotContain("look it over", await HtmlAsync());        // the browser still plays

        browser.State = "ended";
        await UntilAsync(async () => (await HtmlAsync()).Contains("look it over", StringComparison.Ordinal));
        Assert.Equal([true], shown);
        Assert.All(browser.Updates, u => Assert.False(u.Back));
    }

    [Fact]
    public async Task WhoMayNotEditTheHolds_HearsNothingOfSuggestedDirections_AndIsDoneWhenTheHoldsAreStored()
    {
        await OpenAsync();
        using var run = previews.Begin(wall);
        run.Detected([Hold(0.2), Hold(0.4)], Photo);
        await UntilAsync(() => browser.Updates.Any(u => u.Holds.Count == 2));

        run.Directed([(0, Down(), 6)]);
        run.Directing(2);
        await UntilAsync(() => browser.Updates[^1].Stage == "Done");
        Assert.All(browser.Updates, u => Assert.Equal(0, u.Directions));
        Assert.All(browser.Updates.SelectMany(u => u.Holds), h => Assert.True(h is { P: null, M: null }));
    }

    [Fact]
    public async Task SuggestedDirections_ReachTheBrowser_WithHowTheyAreShown()
    {
        await OpenAsync(canEdit: true);
        using var run = previews.Begin(wall);
        run.Detected([Hold(0.2), Hold(0.4), Hold(0.6), Hold(0.8)], Photo);
        await UntilAsync(() => browser.Updates.Any(u => u.Holds.Count == 4));
        Assert.All(browser.Updates, u => Assert.Equal(0, u.Directions));
        Assert.All(browser.Updates[^1].Holds, h => Assert.True(h is { P: null, M: null }));

        run.Directing(3);
        run.Directed([(0, Down(), 6), (1, Down(), 3), (2, Down(), 2.9)]);
        await UntilAsync(() => browser.Updates[^1].Holds.Count == 3);
        Assert.Equal(("Directing", 3), (browser.Updates[^1].Stage, browser.Updates[^1].Directions));
        Assert.Equal(["sure", "unsure", "none"], browser.Updates[^1].Holds.Select(h => h.M));
        Assert.All(browser.Updates[^1].Holds, h => Assert.Equal([0, 0.05], h.P!));
    }

    [Fact]
    public async Task AnEndWithoutHolds_HasOtherButtons()
    {
        browser.State = "ended";
        await OpenAsync();
        using var run = previews.Begin(wall);
        await UntilAsync(() => shown.Count == 1);
        run.Detected([], Photo);
        run.Done();
        await UntilAsync(async () => (await HtmlAsync()).Contains("nothing there", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedSearch_GivesThePageBack_AndTheNextAttemptIsShown()
    {
        await OpenAsync();
        var run = previews.Begin(wall);
        run.Detected([Hold(0.5)], Photo);
        await UntilAsync(() => browser.Updates.Count > 0);
        run.Dispose();
        await UntilAsync(async () => (await HtmlAsync()).Contains("plain line", StringComparison.Ordinal));
        await UntilAsync(() => shown.Count == 2);
        Assert.Equal([true, false], shown);
        Assert.Equal(1, browser.DisposedViews);

        using var next = previews.Begin(wall);
        await UntilAsync(() => browser.Updates[^1].Attempt == next.Attempt);
        Assert.Contains("/photo.jpg", await HtmlAsync());
    }

    [Fact]
    public async Task ComingBackInTheMiddle_IsSaid_AndBringsEveryHold()
    {
        using var run = previews.Begin(wall);
        run.Detected([Hold(0.5), Hold(0.2)], Photo);
        run.Outlined([0], [TrainingLabelSamples.Outline(0.5, 0.5)]);

        await OpenAsync();
        await UntilAsync(() => browser.Updates.Count > 0);
        Assert.True(browser.Updates[0].Back);
        Assert.Equal([true, false], browser.Updates[0].Holds.Select(h => h.T));
    }

    [Fact]
    public async Task WhatGotLostWithTheConnection_IsSentAgain()
    {
        browser.Lost = 3;
        await OpenAsync();
        using var run = previews.Begin(wall);
        run.Detected([Hold(0.5), Hold(0.2)], Photo);
        await UntilAsync(() => browser.Updates.Count > 0);
        Assert.Equal(0, browser.Lost);
        Assert.Equal(2, browser.Updates.Last(u => u.Stage == "Outlining").Holds.Count);
    }

    [Fact]
    public async Task ASearchThatIsOver_IsNotShown()
    {
        using (var run = previews.Begin(wall))
        {
            run.Detected([Hold(0.5)], Photo);
            run.Done();
        }

        await OpenAsync();
        await Task.Delay(150);
        Assert.Contains("plain line", await HtmlAsync());
        Assert.Empty(shown);
    }

    [Fact]
    public async Task APhotoThatDoesNotLoad_LeavesThePlainLine()
    {
        browser.State = "broken";
        await OpenAsync();
        using var run = previews.Begin(wall);
        await UntilAsync(() => shown.Count == 2);
        Assert.Contains("plain line", await HtmlAsync());
    }

    [Fact]
    public async Task AScriptThatDoesNotLoad_LeavesThePlainLine()
    {
        browser.NoScript = true;
        await OpenAsync();
        using var run = previews.Begin(wall);
        await UntilAsync(() => shown.Count == 2);
        Assert.Equal([true, false], shown);
        Assert.Contains("plain line", await HtmlAsync());
    }

    [Fact]
    public async Task TakenOffThePage_ItSaysThatThePhotoIsNoLongerShown()
    {
        await OpenAsync();
        using var run = previews.Begin(wall);
        await UntilAsync(() => shown.Count == 1);
        await page.DisposeAsync();
        await UntilAsync(() => shown.Count == 2);
        Assert.Equal([true, false], shown);
    }

    private static ShapePoint Down() => new() { Dx = 0, Dy = 0.05 };

    private static DetectedHold Hold(double at) => new(at, at, 0.05, null, 0.9, 0.1, 0.08);

    private static Task UntilAsync(Func<bool> met) => UntilAsync(() => Task.FromResult(met()));

    private static async Task UntilAsync(Func<Task<bool>> met)
    {
        for (var i = 0; i < 500; i++)
        {
            if (await met())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.Fail("It did not happen within ten seconds.");
    }

    private async Task<string> HtmlAsync() => (await page.ReadAsync()).Html;

    private Task OpenAsync(bool canEdit = false) => page.OpenAsync<LiveView>(ParameterView.FromDictionary(new Dictionary<string, object?>
    {
        [nameof(LiveView.Subject)] = wall,
        [nameof(LiveView.PhotoUrl)] = "/photo.jpg",
        [nameof(LiveView.CanEdit)] = canEdit,
        [nameof(LiveView.ChildContent)] = Text("plain line"),
        [nameof(LiveView.Found)] = Text("look it over"),
        [nameof(LiveView.Nothing)] = Text("nothing there"),
        [nameof(LiveView.OnShown)] = EventCallback.Factory.Create<bool>(this, shown.Enqueue),
    }));

    private static RenderFragment Text(string text) => builder => builder.AddContent(0, text);
}
