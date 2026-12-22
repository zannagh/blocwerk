// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// Read pages pass through. Other wall pages retain the signed-out static fallback.
/// </summary>
public sealed class PublicWallRedirectTests
{
    private const string Passed = "passed";

    [Theory]
    [InlineData("", false)]
    [InlineData("/3d", false)]
    [InlineData("/inventory", false)]
    [InlineData("/boulders/{b}", false)]
    [InlineData("/boulders/{b}/", false)]
    [InlineData("/", false)]
    [InlineData("/boulders/{b}/variants", true)]
    [InlineData("/update", true)]
    public async Task OnlySecondaryPagesRedirect(string page, bool redirect)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var app = await StartAsync(w, PublicWallsSwitch.On, Substitute.For<IKioskContext>());
        var boulder = w.BoulderId.ToString();

        using var response = await app.GetTestClient().GetAsync($"/walls/{w.Harness.WallId}{page.Replace("{b}", boulder)}");

        Assert.Equal(redirect ? HttpStatusCode.Redirect : HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(redirect ? $"/public/walls/{w.Harness.WallId}" : null, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task APrivateWall_ASignedInCaller_AndTheSwitchOff_GoOnAsBefore()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var on = await StartAsync(w, PublicWallsSwitch.On, Substitute.For<IKioskContext>());
        await using var off = await StartAsync(w, PublicWallsSwitch.Off, Substitute.For<IKioskContext>());
        var wall = $"/walls/{w.Harness.WallId}";

        await AssertPassesAsync(on, PublicReadPipeline.SignedIn(wall));
        await AssertPassesAsync(off, wall);
        await AssertPassesAsync(off, $"{wall}/shared/some-token");
        await w.SetPublicAsync(false);
        await AssertPassesAsync(on, wall);
        await AssertPassesAsync(on, $"{wall}/shared/some-token");
    }

    [Theory]
    [InlineData("/shared/t0ken", "")]
    [InlineData("/shared/t0ken/3d?boulder=7", "/3d?boulder=7")]
    [InlineData("/shared/t0ken/inventory", "/inventory")]
    [InlineData("/boulders/{b}/shared/t0ken", "/boulders/{b}")]
    public async Task AShareLinkOfAPublicWall_LeadsWhoeverIsNoMemberToThePublicPage(string link, string page)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var wall = $"/walls/{w.Harness.WallId}";
        var visitor = VisitFixture.Visitor(w.Harness.WallId);
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);
        var stranger = await w.VisitorBlockingAsync(w.Hidden);

        foreach (var (kiosk, user) in new (IKioskContext, User?)[] { (Substitute.For<IKioskContext>(), null), (Substitute.For<IKioskContext>(), stranger), (visitor, null) })
        {
            await using var app = await StartAsync(w, PublicWallsSwitch.On, kiosk, user);
            using var response = await app.GetTestClient().GetAsync(wall + link.Replace("{b}", w.BoulderId.ToString()));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal(wall + page.Replace("{b}", w.BoulderId.ToString()), response.Headers.Location?.OriginalString);
        }

        await using var asMember = await StartAsync(w, PublicWallsSwitch.On, Substitute.For<IKioskContext>(), w.Hidden);
        await using var onTablet = await StartAsync(w, PublicWallsSwitch.On, tablet);
        await AssertPassesAsync(asMember, wall + link.Replace("{b}", w.BoulderId.ToString()));
        await AssertPassesAsync(onTablet, wall + link.Replace("{b}", w.BoulderId.ToString()));
    }

    /// <summary>The demo's climbers are made up, and the app opens its share link.</summary>
    [Fact]
    public async Task TheDemoWallsShareLink_StaysAsItIs_AlsoWhenTheWallIsPublic()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Walls.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsDemo, true));
        }

        await using var app = await StartAsync(w, PublicWallsSwitch.On, Substitute.For<IKioskContext>());
        await AssertPassesAsync(app, $"/walls/{w.Harness.WallId}/shared/t0ken");
    }

    [Theory]
    [InlineData("/walls/------------------------------------")]
    [InlineData("/walls/0000000000000000000000000000000000-0")]
    public async Task APathShapedLikeAWallButNoId_GoesOnToTheRouter_InsteadOfFailing(string path)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var app = await StartAsync(w, PublicWallsSwitch.On, Substitute.For<IKioskContext>());

        await AssertPassesAsync(app, path);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKioskTablet_OrAVisitLinkSession_KeepsItsPages(bool kiosk)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var session = Substitute.For<IKioskContext>();
        session.IsKiosk.Returns(kiosk);
        session.VisitorExpiresAt.Returns(kiosk ? null : DateTimeOffset.UtcNow.AddHours(1));
        await using var app = await StartAsync(w, PublicWallsSwitch.On, session);

        await AssertPassesAsync(app, $"/walls/{w.Harness.WallId}");
    }

    private static Task AssertPassesAsync(WebApplication app, string path) =>
        AssertPassesAsync(app, new HttpRequestMessage(HttpMethod.Get, path));

    private static async Task AssertPassesAsync(WebApplication app, HttpRequestMessage request)
    {
        using (request)
        using (var response = await app.GetTestClient().SendAsync(request))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(Passed, await response.Content.ReadAsStringAsync());
        }
    }

    // The app's order: authentication, then the redirect, then whatever page would have answered.
    private static async Task<WebApplication> StartAsync(VisitorContentWorld w, PublicWallsSwitch publicWalls, IKioskContext kiosk, User? user = null)
    {
        var current = VisitorContentWorld.Nobody();
        if (user is not null)
        {
            current = Substitute.For<ICurrentUserService>();
            current.GetCurrentUserAsync().Returns(user);
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication(HeaderSignInHandler.Scheme)
            .AddScheme<AuthenticationSchemeOptions, HeaderSignInHandler>(HeaderSignInHandler.Scheme, null);
        builder.Services.AddSingleton(publicWalls);
        builder.Services.AddSingleton(new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, publicWalls));
        builder.Services.AddSingleton(kiosk);
        builder.Services.AddSingleton(current);
        builder.Services.AddSingleton(w.Harness.RootContextFactory);
        builder.Services.AddScoped<PublicGuestReader>();
        builder.Services.AddSingleton(new PublicWallSet(TimeSpan.Zero));
        var app = builder.Build();
        app.UseAuthentication();
        app.UseMiddleware<PublicWallRedirect>();
        app.Run(context => context.Response.WriteAsync(Passed));
        await app.StartAsync();
        return app;
    }
}
