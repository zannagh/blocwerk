// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A live boulder page on a wall of two panels side by side, whose boulder and panels a test changes under it.</summary>
internal sealed class LiveBoulderPage : IAsyncDisposable
{
    private readonly VisitorContentWorld world;
    private readonly List<IComponent> made = [];
    private InteractiveHtmlRenderer renderer = null!;
    private HtmlRootComponent root;
    private WallCacheState cache = null!;
    private KeptBoulderPage kept = null!;

    private LiveBoulderPage(VisitorContentWorld world)
    {
        this.world = world;
        Left = NewPanel(0);
        Right = NewPanel(1);
        Panels.GetPanelsAsync(default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<WallPanelInfo>>([Left, Right]));
        Panels.GetHoldLinksAsync(default).ReturnsForAnyArgs([]);
        Panels.GetPanelHoldsAsync(default, default, default).ReturnsForAnyArgs([]);
        Boulders.GetBoulderAsync(default).ReturnsForAnyArgs(call => Task.FromResult<Boulder?>(Boulder(call.Arg<Guid>())));
        Boulders.GetHistoricGenerationAsync(default, default, default).ReturnsForAnyArgs(_ => Task.FromResult(Earlier));
        Boulders.GetVariantsAsync(default).ReturnsForAnyArgs([]);
        Comments.GetCommentsAsync(default).ReturnsForAnyArgs((new List<BoulderComment>(), 0));
        Videos.GetVideosAsync(default).ReturnsForAnyArgs([]);
    }

    public IWallPanelService Panels { get; } = Substitute.For<IWallPanelService>();

    public IBoulderService Boulders { get; } = Substitute.For<IBoulderService>();

    public ICommentService Comments { get; } = Substitute.For<ICommentService>();

    public IBetaVideoService Videos { get; } = Substitute.For<IBetaVideoService>();

    public IJSRuntime Js { get; } = Substitute.For<IJSRuntime>();

    public WallPanelInfo Left { get; set; }

    public WallPanelInfo Right { get; set; }

    /// <summary>Gets or sets the boulder's holds: how many on the left and on the right panel.</summary>
    public (int Left, int Right) Holds { get; set; } = (2, 1);

    public string Name { get; set; } = "Before";

    /// <summary>Gets or sets a value indicating whether an admin is updating the wall, which hides it from the reader.</summary>
    public bool Updating { get; set; }

    /// <summary>Gets or sets the earlier generation there is a "Then" view of.</summary>
    public int? Earlier { get; set; }

    /// <summary>Gets every panel viewer the page made so far; one that stays is one entry.</summary>
    public IReadOnlyList<MultiPanelViewer> Viewers => made.OfType<MultiPanelViewer>().ToList();

    public static async Task<LiveBoulderPage> OpenAsync(Action<LiveBoulderPage>? before = null, bool untilQuiet = true)
    {
        var page = new LiveBoulderPage(await VisitorContentWorld.CreateAsync());
        before?.Invoke(page);
        await page.StartAsync(untilQuiet);
        return page;
    }

    public static WallPanelInfo NewPanel(int col, int generation = 1) => new(Guid.NewGuid(), col, 0, true, false, generation, false);

    public Task<string> HtmlAsync() => renderer.Dispatcher.InvokeAsync(root.ToHtmlString);

    public Task StepAsync(string direction) => renderer.Dispatcher.InvokeAsync(() => Viewers[^1].OnSwipeNavigate(direction));

    /// <summary>Somebody changed the wall: what the page's cache does then.</summary>
    public void Changed() =>
        typeof(WallCacheState).GetMethod("OnViewerChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cache, [world.Harness.WallId]);

    public Task ShowThenAsync() => renderer.Dispatcher.InvokeAsync(() => (Task)typeof(BoulderDetail)
        .GetMethod("ShowGenerationAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(made.OfType<BoulderDetail>().Single(), [true])!);

    public Guid BoulderId => world.BoulderId;

    /// <summary>Makes another boulder of the wall, as the page's link to it leads there; returns its id.</summary>
    public async Task<Guid> GoToAnotherAsync()
    {
        var id = await world.BoulderAsync(_ => { });
        await renderer.Dispatcher.InvokeAsync(() => kept.GoTo(id));
        return id;
    }

    public async Task<string> UntilAsync(Func<string, bool> shown)
    {
        var html = await HtmlAsync();
        for (var i = 0; i < 500 && !shown(html); i++)
        {
            await Task.Delay(20);
            html = await HtmlAsync();
        }

        Assert.True(shown(html), "The page never showed it.");
        return html;
    }

    public Boulder Boulder(Guid id)
    {
        var boulder = new Boulder
        {
            Id = id, WallId = world.Harness.WallId, Name = Name, CreatedByUserId = world.Harness.Owner.Id, CreatedBy = world.Harness.Owner,
            Wall = new Wall { Id = world.Harness.WallId, Name = "Wall", OwnerId = world.Harness.Owner.Id, CurrentGeneration = 1, UnderMaintenance = Updating },
        };
        foreach (var (panel, count) in new[] { (Left, Holds.Left), (Right, Holds.Right) })
        {
            for (var i = 0; i < count; i++)
            {
                var hold = new Hold { WallId = boulder.WallId, WallPanelId = panel.Id, Generation = 1, X = 0.2 + (0.1 * i), Y = 0.5, Radius = 0.03 };
                boulder.BoulderHolds.Add(new BoulderHold { BoulderId = boulder.Id, HoldId = hold.Id, Hold = hold, Type = HoldType.Normal });
            }
        }

        return boulder;
    }

    public async ValueTask DisposeAsync()
    {
        await renderer.DisposeAsync();
        world.Dispose();
    }

    private async Task StartAsync(bool untilQuiet)
    {
        var feedback = Substitute.For<IBoulderFeedbackService>();
        feedback.GetRatingAsync(default).ReturnsForAnyArgs(new RatingInfo(null, 0, null));
        var votes = Substitute.For<IGradeVoteService>();
        votes.GetAsync(default, default).ReturnsForAnyArgs([]);
        var styles = Substitute.For<IWallStyleService>();
        styles.GetCatalogAsync(default).ReturnsForAnyArgs(BoulderStyleCatalog.BuiltIn);
        var activator = Substitute.For<IComponentActivator>();
        activator.CreateInstance(Arg.Any<Type>()).Returns(call =>
        {
            var component = (IComponent)Activator.CreateInstance(call.Arg<Type>())!;
            made.Add(component);
            return component;
        });
        var h = world.Harness;
        var services = new GuestPageServices(GuestPageRenderTests.Given(world, h.CurrentUser)
            .AddSingleton(feedback).AddSingleton(votes).AddSingleton(styles).AddSingleton(Boulders).AddSingleton(Panels).AddSingleton(activator).AddSingleton(Js).AddSingleton(Comments)
            .AddSingleton<IWallService>(h.WallService).AddSingleton<IAttemptService>(h.AttemptService)
            .AddSingleton(h.WallHoldTypes).AddSingleton(Videos).BuildServiceProvider());
        renderer = new InteractiveHtmlRenderer(services);
        var route = GuestPageRenderTests.Route(world, world.BoulderId);
        route[nameof(KeptBoulderPage.Made)] = (Action<KeptBoulderPage>)(page => kept = page);
        root = await renderer.Dispatcher.InvokeAsync(() =>
            renderer.BeginRenderingComponent(typeof(KeptBoulderPage), ParameterView.FromDictionary(route)));
        if (untilQuiet)
        {
            await root.QuiescenceTask;
        }

        cache = (WallCacheState)services.GetService(typeof(WallCacheState))!;
    }
}
