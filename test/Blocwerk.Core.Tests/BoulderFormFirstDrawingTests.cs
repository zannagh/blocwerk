// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A boulder's form is drawn only once it is filled: a field drawn before that takes in what somebody typed early, and
/// loses it to the name the page writes there afterwards.
/// </summary>
public sealed class BoulderFormFirstDrawingTests
{
    private const string Loading = "Loading...";
    private const string Form = "data-bw-carry=";
    private const string OnlyTheCreator = "Only the creator";
    private const string TurnedOff = "Setting from this tablet is turned off";
    private readonly TaskCompletionSource<BoulderStyleCatalog> styles = new();
    private readonly TaskCompletionSource<IReadOnlyList<WallPanelInfo>> panels = new();

    [Fact]
    public async Task ANewBoulder_ShowsNoField_BeforeItHasItsName()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var page = await OpenAsync<BoulderCreate>(w, w.Harness.CurrentUser);

        await AssertLoadsUntilAsync(page, () => styles.SetResult(BoulderStyleCatalog.BuiltIn));
        await AssertLoadsUntilAsync(page, () => panels.SetResult([]));

        await page.Root.QuiescenceTask;
        Assert.Matches("<input id=\"bw-boulder-name\"[^>]* value=\"[^\"]+\"", await page.HtmlAsync());
    }

    [Fact]
    public async Task AnEditedBoulder_ShowsNoField_BeforeItHasItsName()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var boulder = await w.BoulderAsync(b => b.Name = "Read in full");
        await using var page = await OpenAsync<BoulderRevise>(w, w.Harness.CurrentUser, boulder);

        await AssertLoadsUntilAsync(page, () => styles.SetResult(BoulderStyleCatalog.BuiltIn));
        await AssertLoadsUntilAsync(page, () => panels.SetResult([]));

        await page.Root.QuiescenceTask;
        Assert.Contains("value=\"Read in full\"", await page.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SomebodyElsesBoulder_StillSaysWhoMayEditIt()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var somebody = Substitute.For<ICurrentUserService>();
        somebody.GetCurrentUserAsync().Returns(w.Hidden);
        await using var page = await OpenAsync<BoulderRevise>(w, somebody, w.BoulderId);

        await AssertLoadsUntilAsync(page, () => styles.SetResult(BoulderStyleCatalog.BuiltIn));

        await page.Root.QuiescenceTask;
        var html = await page.HtmlAsync();
        Assert.Contains(OnlyTheCreator, html, StringComparison.Ordinal);
        Assert.DoesNotContain(Form, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATabletThatMayNotSet_StillSaysSo()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);
        tablet.KioskWallId.Returns(w.Harness.WallId);
        await using var page = await OpenAsync<BoulderCreate>(w, VisitorContentWorld.Nobody(), kiosk: tablet);

        await AssertLoadsUntilAsync(page, () => styles.SetResult(BoulderStyleCatalog.BuiltIn));

        await page.Root.QuiescenceTask;
        var html = await page.HtmlAsync();
        Assert.Contains(TurnedOff, html, StringComparison.Ordinal);
        Assert.DoesNotContain(Form, html, StringComparison.Ordinal);
    }

    private static async Task AssertLoadsUntilAsync(Page page, Action answer)
    {
        var html = await page.HtmlAsync();
        Assert.Contains(Loading, html, StringComparison.Ordinal);
        Assert.DoesNotContain(Form, html, StringComparison.Ordinal);
        Assert.DoesNotContain(OnlyTheCreator, html, StringComparison.Ordinal);
        await page.Renderer.Dispatcher.InvokeAsync(answer);
    }

    private async Task<Page> OpenAsync<TPage>(VisitorContentWorld w, ICurrentUserService user, Guid? boulder = null, IKioskContext? kiosk = null)
        where TPage : IComponent
    {
        var wallStyles = Substitute.For<IWallStyleService>();
        wallStyles.GetCatalogAsync(default).ReturnsForAnyArgs(styles.Task);
        var wallPanels = Substitute.For<IWallPanelService>();
        wallPanels.GetPanelsAsync(default).ReturnsForAnyArgs(panels.Task);
        var given = GuestPageRenderTests.Given(w, user).AddSingleton(wallStyles).AddSingleton(wallPanels)
            .AddSingleton<IBoulderService>(w.Harness.BoulderService).AddSingleton<IWallService>(w.Harness.WallService)
            .AddSingleton(w.Harness.WallHoldTypes).AddSingleton(kiosk ?? Substitute.For<IKioskContext>());
        var renderer = new InteractiveHtmlRenderer(new GuestPageServices(given.BuildServiceProvider()));
        var route = GuestPageRenderTests.Route(w, boulder);
        var root = await renderer.Dispatcher.InvokeAsync(
            () => renderer.BeginRenderingComponent(typeof(TPage), ParameterView.FromDictionary(route)));
        return new Page(renderer, root);
    }

    private sealed record Page(InteractiveHtmlRenderer Renderer, HtmlRootComponent Root) : IAsyncDisposable
    {
        public Task<string> HtmlAsync() => Renderer.Dispatcher.InvokeAsync(Root.ToHtmlString);

        public ValueTask DisposeAsync() => Renderer.DisposeAsync();
    }
}
