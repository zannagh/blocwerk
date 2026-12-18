// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A signed-out visitor of a public wall never reaches the interactive wall and boulder pages (or any other page of the
/// wall): they are sent to the static ones, so no circuit and no handler is ever theirs. Everybody else, every wall that
/// is not public, share links and every wall with the switch off go on as before.
/// </summary>
public sealed class PublicWallRedirectTests
{
    private const string Passed = "passed";

    [Theory]
    [InlineData("", "")]
    [InlineData("/3d", "")]
    [InlineData("/inventory", "")]
    [InlineData("/boulders/{b}", "/boulders/{b}")]
    [InlineData("/boulders/{b}/", "/boulders/{b}")]
    [InlineData("/", "")]
    [InlineData("/boulders/{b}/variants", "")]
    public async Task ASignedOutVisitor_OfAPublicWall_GoesToItsStaticPage(string page, string target)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var app = await StartAsync(w, PublicWallsSwitch.On, Substitute.For<IKioskContext>());
        var boulder = w.BoulderId.ToString();

        using var response = await app.GetTestClient().GetAsync($"/walls/{w.Harness.WallId}{page.Replace("{b}", boulder)}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/public/walls/{w.Harness.WallId}{target.Replace("{b}", boulder)}", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task APrivateWall_AShareLink_ASignedInCaller_AndTheSwitchOff_GoOnAsBefore()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var on = await StartAsync(w, PublicWallsSwitch.On, Substitute.For<IKioskContext>());
        await using var off = await StartAsync(w, PublicWallsSwitch.Off, Substitute.For<IKioskContext>());
        var wall = $"/walls/{w.Harness.WallId}";

        await AssertPassesAsync(on, $"{wall}/shared/some-token");
        await AssertPassesAsync(on, PublicReadPipeline.SignedIn(wall));
        await AssertPassesAsync(off, wall);
        await w.SetPublicAsync(false);
        await AssertPassesAsync(on, wall);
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
    private static async Task<WebApplication> StartAsync(VisitorContentWorld w, PublicWallsSwitch publicWalls, IKioskContext kiosk)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication(HeaderSignInHandler.Scheme)
            .AddScheme<AuthenticationSchemeOptions, HeaderSignInHandler>(HeaderSignInHandler.Scheme, null);
        builder.Services.AddSingleton(publicWalls);
        builder.Services.AddSingleton(new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, publicWalls));
        builder.Services.AddSingleton(kiosk);
        builder.Services.AddSingleton(new PublicWallSet(TimeSpan.Zero));
        var app = builder.Build();
        app.UseAuthentication();
        app.UseMiddleware<PublicWallRedirect>();
        app.Run(context => context.Response.WriteAsync(Passed));
        await app.StartAsync();
        return app;
    }
}
