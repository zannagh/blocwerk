// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Web.Access;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The circuit walk (threat review §5): the interactive wall, boulder, 3D and hold inventory pages are what an anonymous
/// circuit could fire handlers on. A signed-out visitor of a public wall never gets one of them: every route of those
/// pages (but the share links') sends them to a static page with no handler, so there is no handler to fire. Read from
/// the pages' own route attributes, so a new route of theirs is walked too. A static page's load is counted per address.
/// </summary>
public sealed class PublicPageCircuitWalkTests
{
    private const string Passed = "passed";

    [Fact]
    public async Task EveryRouteOfTheInteractivePages_SendsASignedOutVisitorOfAPublicWall_ToAStaticPage()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var app = await StartAsync(w, new PublicPageBucket());
        var walked = 0;

        foreach (var template in Routes())
        {
            var path = template
                .Replace("{WallId:guid}", w.Harness.WallId.ToString(), StringComparison.Ordinal)
                .Replace("{BoulderId:guid}", w.BoulderId.ToString(), StringComparison.Ordinal);
            using var response = await app.GetTestClient().GetAsync(path);

            Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{template} answered {response.StatusCode}");
            Assert.StartsWith($"/public/walls/{w.Harness.WallId}", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
            walked++;
        }

        Assert.Equal(4, walked);
    }

    [Fact]
    public async Task AStaticPagesLoad_IsCountedPerAddress_BeforeItRuns()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var app = await StartAsync(w, new PublicPageBucket(2, TimeSpan.FromHours(1)));
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 3; i++)
        {
            using var response = await app.GetTestClient().GetAsync($"/public/walls/{w.Harness.WallId}");
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task AllStaticPages_AreCounted_ForACallerWithNothing_AndForASignedInStranger()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var app = await StartAsync(w, new PublicPageBucket(4, TimeSpan.FromHours(1)), signIn: true);
        var client = app.GetTestClient();

        using var list = await client.GetAsync("/public/walls");
        using var wall = await client.GetAsync($"/public/walls/{w.Harness.WallId}");
        using var boulder = await client.GetAsync($"/public/walls/{w.Harness.WallId}/boulders/{w.BoulderId}");
        using var signedIn = await client.SendAsync(PublicReadPipeline.SignedIn($"/public/walls/{w.Harness.WallId}"));
        using var refused = await client.SendAsync(PublicReadPipeline.SignedIn($"/public/walls/{w.Harness.WallId}/boulders/{w.BoulderId}"));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests],
            new[] { list.StatusCode, wall.StatusCode, boulder.StatusCode, signedIn.StatusCode, refused.StatusCode });
    }

    // The non-share routes of the four interactive pages.
    private static IEnumerable<string> Routes() =>
        new[] { typeof(WallDetail), typeof(BoulderDetail), typeof(Wall3D), typeof(WallHoldInventory) }
            .SelectMany(t => t.GetCustomAttributes(typeof(RouteAttribute), inherit: false).Cast<RouteAttribute>())
            .Select(r => r.Template)
            .Where(t => !t.Contains("{ShareToken}", StringComparison.Ordinal));

    // The app's order for these: the redirect, the static pages' limit, then whatever page would have answered.
    private static async Task<WebApplication> StartAsync(VisitorContentWorld w, PublicPageBucket limiter, bool signIn = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication(HeaderSignInHandler.Scheme)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, HeaderSignInHandler>(HeaderSignInHandler.Scheme, null);
        builder.Services.AddSingleton(PublicWallsSwitch.On);
        builder.Services.AddSingleton(new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On));
        builder.Services.AddSingleton(Substitute.For<IKioskContext>());
        builder.Services.AddSingleton(new PublicWallSet(TimeSpan.Zero));
        builder.Services.AddSingleton(limiter);
        var app = builder.Build();
        if (signIn)
        {
            app.UseAuthentication();
        }

        app.UseMiddleware<PublicWallRedirect>();
        app.UseMiddleware<PublicPageReadLimit>();
        app.Run(context => context.Response.WriteAsync(Passed));
        await app.StartAsync();
        return app;
    }
}
