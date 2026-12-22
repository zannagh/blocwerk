// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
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
/// Walk the real route attributes. Each interactive public route must be recognized by the circuit
/// caps and the anonymous request write guard. Static fallback pages keep their rate limit.
/// </summary>
public sealed class PublicPageCircuitWalkTests
{
    private const string Passed = "passed";

    [Fact]
    public async Task EveryPublicInteractiveRoute_IsAnAnonymousReadCoveredByLiveCaps()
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

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(AnonymousReadRoutes.IsRead("GET", path));
            Assert.True(PublicWallRedirect.TryLiveWall(path, out var id));
            Assert.Equal(w.Harness.WallId, id);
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
        builder.Services.AddSingleton(w.Harness.RootContextFactory);
        builder.Services.AddSingleton(VisitorContentWorld.Nobody());
        builder.Services.AddScoped<PublicGuestReader>();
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
