// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Core.Tests.AppleWeb;
using Blocwerk.Core.Tests.Demo;
using Blocwerk.Web.Components.Layout;
using Blocwerk.Web.Components.Pages;
using Blocwerk.Web.Components.Pages.Public;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The anonymous entry points and the static directory that opens from them.</summary>
public sealed class GuestWallsTests
{
    [Fact]
    public async Task SignInUsesOneCheckedBoxAndLabelledProviderButtons()
    {
        using var h = new WallTestHarness();
        using var apple = new AppleWebHarness();
        var (services, guests) = Services(h);
        var values = new Dictionary<string, string?>();
        foreach (var name in new[] { "GitHub", "Google", "Microsoft" })
        {
            values[$"Blocwerk:{name}OAuth:Enabled"] = "true";
            values[$"Blocwerk:{name}OAuth:ClientId"] = "client";
            values[$"Blocwerk:{name}OAuth:ClientSecret"] = "secret";
        }

        services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder().AddInMemoryCollection(values).Build()));
        services.AddSingleton(apple.Web);
        services.AddSingleton(Substitute.For<AntiforgeryStateProvider>());
        var html = await PublicPageLookTests.RenderAsync<OAuthSelect>(null, new(), services);
        Assert.DoesNotContain("Continue as a guest", html);
        Assert.DoesNotContain("bw-tabbar", html);
        Assert.Equal(1, html.Split("type=\"checkbox\"").Length - 1);
        Assert.Contains("name=\"keepSignedIn\" value=\"true\" checked", html);
        foreach (var name in new[] { "Apple", "GitHub", "Google", "Microsoft" })
        {
            Assert.Contains($"aria-label=\"Sign in with {name}\" title=\"Sign in with {name}\"", html);
        }

        await PublicWallListTests.SeedAsync(h, "Board");
        await guests.RefreshAsync(default);
        Assert.Contains("Continue as a guest", await PublicPageLookTests.RenderAsync<OAuthSelect>(null, new(), services));
    }

    [Theory]
    [InlineData("/tools", true)]
    [InlineData("/guides", true)]
    [InlineData("/guides/homewalls/volumes", true)]
    [InlineData("/walls/123/shared/token", false)]
    [InlineData("/kiosk/users", false)]
    [InlineData("/terms", false)]
    [InlineData("/privacy", false)]
    [InlineData("/support", false)]
    [InlineData("/oauth-select", false)]
    public void OnlyToolsAndGuidesAddTheBarInMainLayout(string path, bool expected) =>
        Assert.Equal(expected, GuestTabBar.IsToolsPage(path));

    [Fact]
    public async Task OnlyPublicWallsAreListedTwentyAtATime()
    {
        using var h = new WallTestHarness();
        var ids = await PublicWallListTests.SeedAsync(h, Enumerable.Range(1, 21).Select(i => $"Board {i:00}").ToArray());
        var (services, guests) = Services(h);
        Assert.False(guests.Available);
        await guests.RefreshAsync(default);
        Assert.True(guests.Available);
        var first = await ListAsync(services);
        Assert.Equal(20, first.Split("class=\"wall-card\"").Length - 1);
        Assert.Contains($"/public/walls/{ids[0]}", first);
        Assert.Contains("page=1", first);
        Assert.DoesNotContain("Previous", first);
        Assert.DoesNotContain("Test Wall", first);
        Assert.DoesNotContain(h.Owner.DisplayName!, first);
        Assert.DoesNotContain("Board 21", first);
        var second = await ListAsync(services, page: 1);
        Assert.Contains("Board 21", second);
        Assert.Contains("Previous", second);
        Assert.DoesNotContain("Next", second);
        Assert.Contains("Continue as a guest", await PublicPageLookTests.RenderAsync<GuestEntry>(null, new(), services));
    }

    [Fact]
    public async Task OnlyAConfiguredReadyDemoOffersItsShareLink()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var demo = await DemoSourceScenario.CopyAsync(h);
        foreach (var id in new Guid?[] { null, h.WallId, demo.WallId })
        {
            var (services, guests) = Services(h, id);
            var expected = id == demo.WallId;
            await guests.RefreshAsync(default);
            var entry = await PublicPageLookTests.RenderAsync<GuestEntry>(null, new(), services);
            Assert.Equal(expected, entry.Contains("Continue as a guest", StringComparison.Ordinal));
            var html = await ListAsync(services);
            Assert.Equal(expected, html.Contains($"/walls/{demo.WallId}/shared/{demo.ShareToken}", StringComparison.Ordinal));
            Assert.Equal(expected ? 1 : 0, html.Split("class=\"wall-card\"").Length - 1);
            Assert.Equal(expected, html.Contains(">Demo<", StringComparison.Ordinal));
            Assert.Equal(!expected, html.Contains("No wall is public yet.", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task DisabledDirectoryAnswers404AndOffersNoEntry()
    {
        using var h = new WallTestHarness();
        await PublicWallListTests.SeedAsync(h, "Board");
        var (services, guests) = Services(h, enabled: false);
        await guests.RefreshAsync(default);
        Assert.False(guests.Available);
        Assert.DoesNotContain("Board", await ListAsync(services, status: 404));
    }

    private static (IServiceCollection Services, GuestWalls Guests) Services(WallTestHarness h, Guid? demo = null, bool enabled = true)
    {
        var settings = new BlocwerkSettings(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Blocwerk:DemoWallId"] = demo?.ToString() }).Build());
        var reads = new PublicOnlyDbContextFactory(h.RootContextFactory, enabled ? PublicWallsSwitch.On : PublicWallsSwitch.Off);
        var guests = new GuestWalls(reads, new PublicWallSet(TimeSpan.Zero), h.RootContextFactory, settings, NullLogger<GuestWalls>.Instance);
        return (new ServiceCollection().AddSingleton(guests).AddSingleton(new PublicWallList(reads)), guests);
    }

    private static async Task<string> ListAsync(IServiceCollection services, int page = 0, int status = 200)
    {
        var feature = new PublicPageLookTests.CapturingResponseFeature();
        var http = new DefaultHttpContext();
        http.Features.Set<IHttpResponseFeature>(feature);
        http.Request.QueryString = new QueryString($"?page={page}");
        var html = await PublicPageLookTests.RenderAsync<PublicWallsPage>(http, new(), services);
        feature.Start();
        Assert.Equal(status, http.Response.StatusCode);
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        return html;
    }
}
