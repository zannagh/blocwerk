// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>/home and / lead to the home gym, and /home/choose offers the gyms and saves the one picked.</summary>
public sealed class GymHomePageTests : IComponentActivator
{
    private readonly List<IComponent> made = [];
    private readonly SiteNavigation navigation = new();

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task HomeAndTheStartPage_LeadToTheGym(bool start, bool hidden)
    {
        using var h = new WallTestHarness();
        var climber = await GymKit.AccountAsync(h, "climber");
        var (gymId, _) = await GymKit.GymAsync(h);
        await MeProfileControllerTests.RealCurrentUser(h, climber).SetHomeGymAsync(gymId);
        if (hidden)
        {
            await GymKit.HideAsync(h, gymId);
        }

        if (start)
        {
            await RenderAsync<Home>(h, climber);
        }
        else
        {
            await RenderAsync<HomeWall>(h, climber);
        }

        Assert.EndsWith(hidden ? "/home/choose" : $"/gyms/{gymId}", navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChooseHome_OffersTheShownGyms_AndSavesThePickedOne()
    {
        using var h = new WallTestHarness();
        var climber = await GymKit.AccountAsync(h, "climber");
        var (gymId, _) = await GymKit.GymAsync(h);
        var (hiddenId, _) = await GymKit.GymAsync(h, "Keller");
        await GymKit.HideAsync(h, hiddenId);

        var html = await RenderAsync<ChooseHome>(h, climber, () => made.OfType<GymHomePicker>().Single().OnPick.InvokeAsync(gymId));

        Assert.Contains("Choose your home</h1>", html, StringComparison.Ordinal);
        Assert.Contains(">Blockhaus</button>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Keller", html, StringComparison.Ordinal);
        Assert.Equal((null, gymId), await GymHomeTests.HomeAsync(h, climber));
        Assert.EndsWith($"/gyms/{gymId}", navigation.Uri, StringComparison.Ordinal);
    }

    public IComponent CreateInstance(Type componentType)
    {
        var component = (IComponent)Activator.CreateInstance(componentType)!;
        made.Add(component);
        return component;
    }

    private async Task<string> RenderAsync<TPage>(WallTestHarness h, User who, Func<Task>? tap = null)
        where TPage : IComponent
    {
        var walls = Substitute.For<IWallService>();
        walls.GetMyWallsAsync().Returns([]);
        var auth = Substitute.For<AuthenticationStateProvider>();
        auth.GetAuthenticationStateAsync().Returns(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("test"))));
        var given = new ServiceCollection().AddLogging().AddSingleton<IComponentActivator>(this)
            .AddSingleton<NavigationManager>(navigation).AddSingleton(auth)
            .AddSingleton(Substitute.For<IHttpContextAccessor>())
            .AddSingleton<ICurrentUserService>(MeProfileControllerTests.RealCurrentUser(h, who))
            .AddSingleton<IGymService>(GymKit.ServiceAs(h, who)).AddSingleton(walls)
            .AddSingleton(Substitute.For<IKioskContext>()).AddSingleton(h.RootContextFactory).AddSingleton(PublicWallsSwitch.On)
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(new GuestPageServices(given));
        var html = await renderer.RenderLiveAsync<TPage>([]);
        var shown = html();
        if (tap is not null)
        {
            await renderer.Dispatcher.InvokeAsync(tap);
        }

        return shown;
    }

    private sealed class SiteNavigation : NavigationManager
    {
        public SiteNavigation() => Initialize("http://localhost/", "http://localhost/");

        protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).ToString();
    }
}
