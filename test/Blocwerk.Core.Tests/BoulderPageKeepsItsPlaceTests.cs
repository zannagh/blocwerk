// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Somebody else changes the boulder or its wall while the page is open: the page takes the change and stays where its
/// viewer is. The panel viewer is the same one all along, and with it the zoom, which lives in its elements.
/// </summary>
public sealed partial class BoulderPageKeepsItsPlaceTests
{
    [Fact]
    public async Task AChange_ShowsOnTheSecondPanel_WithoutLeavingIt()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        await page.StepAsync("right");
        Assert.Contains(Photo(page.Right), await page.HtmlAsync(), StringComparison.Ordinal);

        (page.Name, page.Holds) = ("After", (2, 3));
        page.Changed();

        var html = await page.UntilAsync(h => h.Contains("After", StringComparison.Ordinal) && Marked(h) == 3);
        Assert.Contains(Photo(page.Right), html, StringComparison.Ordinal);
        Assert.Single(page.Viewers);
    }

    [Fact]
    public async Task ANewPhoto_AppearsAtTheSamePlace()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        await page.StepAsync("right");

        page.Right = LiveBoulderPage.NewPanel(1, generation: 2);
        page.Changed();

        await page.UntilAsync(h => h.Contains(Photo(page.Right), StringComparison.Ordinal) && Marked(h) == 1);
        Assert.Single(page.Viewers);
    }

    [Fact]
    public async Task ABoulderThatLeftThePanel_IsShownWhereItIsNow()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        await page.StepAsync("right");

        page.Holds = (3, 0);
        page.Changed();

        await page.UntilAsync(h => h.Contains(Photo(page.Left), StringComparison.Ordinal) && Marked(h) == 3);
        Assert.Single(page.Viewers);
    }

    [Fact]
    public async Task AStepBegunBeforeTheChange_EndsOnTheNewPhoto()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        var loaded = new TaskCompletionSource<bool>();
        page.Js.InvokeAsync<bool>("bwViewport.preloadImage", Arg.Any<object?[]?>()).Returns(_ => new ValueTask<bool>(loaded.Task));
        var step = page.StepAsync("right");

        (page.Name, page.Right) = ("After", LiveBoulderPage.NewPanel(1, generation: 2));
        page.Changed();
        await page.UntilAsync(h => h.Contains("After", StringComparison.Ordinal));
        loaded.SetResult(true);
        await step;

        var html = await page.HtmlAsync();
        Assert.Contains(Photo(page.Right), html, StringComparison.Ordinal);
        Assert.Equal(1, Marked(html));
    }

    [Fact]
    public async Task UntilTheChangeIsRead_AndWhenItCannotBe_ThePanelStays()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        await page.StepAsync("right");
        var asked = new TaskCompletionSource();
        var answer = new TaskCompletionSource<IReadOnlyList<WallPanelInfo>>();
        page.Panels.GetPanelsAsync(default).ReturnsForAnyArgs(_ =>
        {
            asked.TrySetResult();
            return answer.Task;
        });

        page.Name = "After";
        page.Changed();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var waiting = await page.HtmlAsync();
        Assert.Contains(Photo(page.Right), waiting, StringComparison.Ordinal);
        Assert.Equal(1, Marked(waiting));

        answer.SetException(new TimeoutException("no answer"));
        var html = await page.UntilAsync(h => h.Contains("After", StringComparison.Ordinal));
        Assert.Contains(Photo(page.Right), html, StringComparison.Ordinal);
        Assert.Equal(1, Marked(html));
        Assert.Single(page.Viewers);
    }

    [Fact]
    public async Task OfTwoLoadsAtOnce_TheLaterOneStays()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        var asked = new TaskCompletionSource();
        var slow = new TaskCompletionSource<IReadOnlyList<WallPanelInfo>>();
        page.Panels.GetPanelsAsync(default).ReturnsForAnyArgs(_ =>
        {
            asked.TrySetResult();
            return slow.Task;
        });
        page.Changed();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var old = page.Left;
        page.Left = LiveBoulderPage.NewPanel(0, generation: 2);
        page.Panels.GetPanelsAsync(default).ReturnsForAnyArgs([page.Left, page.Right]);
        page.Changed();
        await page.UntilAsync(h => h.Contains(Photo(page.Left), StringComparison.Ordinal));

        slow.SetResult([old, page.Right]);
        await Task.Delay(300);
        var html = await page.HtmlAsync();
        Assert.Contains(Photo(page.Left), html, StringComparison.Ordinal);
        Assert.Equal(2, Marked(html));
    }

    [Fact]
    public async Task WhenTheLaterReadFails_TheEarlierOneShows()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        var (asked, slow) = SlowBoulder(page);
        page.Changed();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var failed = new TaskCompletionSource();
        page.Boulders.GetBoulderAsync(default).ReturnsForAnyArgs(_ =>
        {
            failed.TrySetResult();
            return Task.FromException<Boulder?>(new TimeoutException("no answer"));
        });
        page.Changed();
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        (page.Name, page.Holds) = ("After", (3, 1));
        slow.SetResult(page.Boulder(page.BoulderId));
        await page.UntilAsync(h => h.Contains("After", StringComparison.Ordinal) && Marked(h) == 3);
    }

    [Fact]
    public async Task ALateAnswerForTheLastBoulder_DoesNotLandOnTheNextOne()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        var (asked, slow) = SlowBoulder(page);
        page.Changed();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));

        page.Name = "Late answer";
        var late = page.Boulder(page.BoulderId);
        (page.Name, page.Holds) = ("The next one", (3, 0));
        page.Boulders.GetBoulderAsync(default).ReturnsForAnyArgs(call => Task.FromResult<Boulder?>(page.Boulder(call.Arg<Guid>())));
        await page.GoToAnotherAsync();
        await page.UntilAsync(h => h.Contains("The next one", StringComparison.Ordinal) && Marked(h) == 3);

        slow.SetResult(late);
        await Task.Delay(300);
        var html = await page.HtmlAsync();
        Assert.Contains("The next one", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Late answer", html, StringComparison.Ordinal);
        Assert.Equal(3, Marked(html));
    }

    [Fact]
    public async Task ANewPhoto_AppearsOnlyOnceItHasLoaded()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        var asked = new TaskCompletionSource();
        var loaded = new TaskCompletionSource<bool>();
        page.Js.InvokeAsync<bool>("bwViewport.preloadImage", Arg.Any<object?[]?>()).Returns(_ =>
        {
            asked.TrySetResult();
            return new ValueTask<bool>(loaded.Task);
        });

        var old = page.Left;
        page.Left = LiveBoulderPage.NewPanel(0, generation: 2);
        page.Changed();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains(Photo(old), await page.HtmlAsync(), StringComparison.Ordinal);

        loaded.SetResult(true);
        await page.UntilAsync(h => h.Contains(Photo(page.Left), StringComparison.Ordinal) && Marked(h) == 2);
    }

    [Fact]
    public async Task AnotherStateOfTheWall_OpensAfresh_AndThenStaysToo()
    {
        await using var page = await LiveBoulderPage.OpenAsync();
        page.Earlier = 0;
        page.Changed();
        await page.StepAsync("right");
        var then = LiveBoulderPage.NewPanel(0, generation: 0);
        var hold = new Hold { WallPanelId = then.Id, Generation = 0, X = 0.5, Y = 0.5, Radius = 0.03 };
        page.Panels.GetPanelsAsync(Arg.Any<Guid>(), 0, Arg.Any<CancellationToken>()).Returns([then]);
        page.Boulders.GetBoulderHoldsAtGenerationAsync(default, default, default, default)
            .ReturnsForAnyArgs([new BoulderHoldAtGeneration(hold, HoldType.Normal, HoldUsage.HandAndFoot)]);
        await page.UntilAsync(_ => page.Boulders.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IBoulderService.GetHistoricGenerationAsync)) > 1);

        await page.ShowThenAsync();
        await page.UntilAsync(h => h.Contains(Photo(then), StringComparison.Ordinal) && Marked(h) == 1);
        Assert.Equal(2, page.Viewers.Count);

        page.Name = "After";
        page.Changed();
        await page.UntilAsync(h => h.Contains("After", StringComparison.Ordinal) && h.Contains(Photo(then), StringComparison.Ordinal));
        Assert.Equal(2, page.Viewers.Count);
    }

    // From now on the boulder is asked for, and answered only by the test.
    private static (TaskCompletionSource Asked, TaskCompletionSource<Boulder?> Answer) SlowBoulder(LiveBoulderPage page)
    {
        var asked = new TaskCompletionSource();
        var answer = new TaskCompletionSource<Boulder?>();
        page.Boulders.GetBoulderAsync(default).ReturnsForAnyArgs(_ =>
        {
            asked.TrySetResult();
            return answer.Task;
        });
        return (asked, answer);
    }

    // The photo of the panel on screen; an arrow or a prefetch names no panel in the HTML.
    private static string Photo(WallPanelInfo panel) => $"/panels/{panel.Id}/photo";

    private static int Marked(string html) => Outline().Count(html);

    [GeneratedRegex("class=\"hold-shine[ \"]")]
    private static partial Regex Outline();
}
