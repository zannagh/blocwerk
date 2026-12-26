// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A visitor's boulder pages carry a member's buttons, marked for the pill and for nothing else; somebody signed in who is
/// no member gets none of it.
/// </summary>
public sealed class VisitorButtonsTests
{
    [Fact]
    public async Task AGymsBoulder_HasTheButtonsAndThePill_AndStillNothingOfAnybody()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        var route = new Dictionary<string, object?>
        {
            [nameof(PublicGymBoulderPage.GymId)] = w.GymId,
            [nameof(PublicGymBoulderPage.BoulderId)] = w.Red,
        };

        var html = (await GymPageKit.RenderAsync<PublicGymBoulderPage>(h, null, "public/gyms", route, js: Substitute.For<IJSRuntime>())).Html;

        AssertMarked(html, ["log", "vote", "rate", "comment", "video"]);
        Assert.DoesNotContain("data-visitor=\"save\"", html, StringComparison.Ordinal);
        var back = Uri.EscapeDataString($"/gyms/{w.GymId}/boulders/{w.Red}");
        Assert.Contains($"href=\"/signup?returnUrl={back}\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/account/login?returnUrl={back}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-wall", html, StringComparison.Ordinal);
        w.AssertNothingUnseen(html);
        foreach (var data in new[] { "comment-row", "No comments", "rating-count", "rating-summary", "beta-count", "vote-said" })
        {
            Assert.DoesNotContain(data, html, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APublicWallsBoulders_HaveTheButtonsOnlyForSomebodySignedOut(bool signedIn)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var user = VisitorContentWorld.Nobody();
        if (signedIn)
        {
            w.Harness.ActingUser = await w.VisitorBlockingAsync(w.Hidden);
            user = w.Harness.CurrentUser;
        }

        var live = (await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, user, GuestPageRenderTests.Route(w, w.BoulderId))).Html;
        var still = await StaticBoulderAsync(w, signedIn);

        foreach (var html in new[] { live, still })
        {
            Assert.DoesNotContain("data-bw-action", html, StringComparison.Ordinal);
            if (signedIn)
            {
                Assert.DoesNotContain("data-visitor", html, StringComparison.Ordinal);
                Assert.DoesNotContain("visitor-pill", html, StringComparison.Ordinal);
            }
            else
            {
                AssertMarked(html, ["log", "vote", "save", "rate", "comment", "video"]);
                Assert.Contains("data-wall=\"true\"", html, StringComparison.Ordinal);
                Assert.Contains($"href=\"/signup?returnUrl={Uri.EscapeDataString($"/walls/{w.Harness.WallId}/boulders/{w.BoulderId}")}\"", html, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void OnATablet_OrInAVisitByLink_TheStaticPagesHaveNone(bool tablet, bool visit, bool expected)
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(tablet);
        kiosk.VisitorWallId.Returns(visit ? Guid.NewGuid() : null);
        using var services = new ServiceCollection().AddSingleton(kiosk).BuildServiceProvider();

        Assert.Equal(expected, SignedOutVisitor.Is(new DefaultHttpContext { RequestServices = services }));
    }

    // Each kind is there, and no marked control is greyed out.
    private static void AssertMarked(string html, string[] kinds)
    {
        foreach (var kind in kinds)
        {
            Assert.Contains($"data-visitor=\"{kind}\"", html, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("data-bw-action", html, StringComparison.Ordinal);
        Assert.All(
            html.Split('<').Where(tag => tag.Contains("data-visitor=", StringComparison.Ordinal)),
            tag => Assert.DoesNotContain(" disabled", tag, StringComparison.Ordinal));
    }

    private static async Task<string> StaticBoulderAsync(VisitorContentWorld w, bool signedIn)
    {
        var http = new DefaultHttpContext();
        if (signedIn)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity("test"));
        }

        var services = new ServiceCollection();
        services.AddSingleton(new PublicWallPages(
            new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On), w.Harness.RootContextFactory, w.Visits));
        services.AddSingleton(VisitorContentWorld.Nobody());
        services.AddCascadingValue(_ => (HttpContext)http);
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        var route = new Dictionary<string, object?>
        {
            [nameof(PublicBoulderPage.WallId)] = w.Harness.WallId,
            [nameof(PublicBoulderPage.BoulderId)] = w.BoulderId,
        };
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PublicBoulderPage>(Microsoft.AspNetCore.Components.ParameterView.FromDictionary(route))).ToHtmlString());
    }
}
