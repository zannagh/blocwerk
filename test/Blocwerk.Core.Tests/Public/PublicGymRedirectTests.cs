// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Security.Claims;
using Blocwerk.Authentication;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A gym's address opened without an account, through the app's real sign-in order and pages that need an account. The host
/// has no database: no public wall is there, and none is asked for.
/// </summary>
public sealed class PublicGymRedirectTests
{
    private const string Gym = "/gyms/3f2504e0-4f89-11d3-9a0c-0305e82c3301";
    private const string Section = Gym + "/sections/4f2504e0-4f89-11d3-9a0c-0305e82c3301";
    private const string Boulder = Gym + "/boulders/4f2504e0-4f89-11d3-9a0c-0305e82c3301";

    [Theory]
    [InlineData("/gyms", "/public/gyms")]
    [InlineData(Gym, "/public" + Gym)]
    [InlineData(Section, "/public" + Section)]
    [InlineData(Boulder, "/public" + Boulder)]
    [InlineData(Gym + "/settings", null)]
    [InlineData("/gyms/create", null)]
    public async Task SignedOut_AGymsPages_LeadToTheVisitorsOnes_TheRestToTheSignIn(string path, string? expected)
    {
        await using var app = await StartAsync(PublicWallsSwitch.On, Substitute.For<IKioskContext>());
        using var response = await app.GetTestClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        AssertLeadsTo(expected, response);
    }

    [Fact]
    public async Task SwitchedOff_OrOnATablet_OrInAVisit_TheSignInStays()
    {
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);
        var visit = Substitute.For<IKioskContext>();
        visit.VisitorExpiresAt.Returns(DateTimeOffset.UtcNow.AddHours(1));
        foreach (var (publicWalls, kiosk) in new[]
                 {
                     (PublicWallsSwitch.Off, Substitute.For<IKioskContext>()), (PublicWallsSwitch.On, tablet), (PublicWallsSwitch.On, visit),
                 })
        {
            await using var app = await StartAsync(publicWalls, kiosk);
            using var response = await app.GetTestClient().GetAsync(Gym);
            Assert.DoesNotContain("/public/", response.Headers.Location?.ToString() ?? string.Empty, StringComparison.Ordinal);
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task SignedIn_TheGymsOwnPageAnswers()
    {
        await using var app = await StartAsync(PublicWallsSwitch.On, Substitute.For<IKioskContext>());
        var client = app.GetTestClient();
        using var signedIn = await client.GetAsync("/in");
        using var request = new HttpRequestMessage(HttpMethod.Get, Gym);
        request.Headers.Add("Cookie", signedIn.Headers.GetValues("Set-Cookie").Select(c => c.Split(';', 2)[0]));
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static void AssertLeadsTo(string? expected, HttpResponseMessage response)
    {
        var location = response.Headers.Location!;
        var path = location.IsAbsoluteUri ? location.AbsolutePath : location.ToString();
        Assert.Equal(expected ?? "/account/login", path);
    }

    private static async Task<WebApplication> StartAsync(PublicWallsSwitch publicWalls, IKioskContext kiosk)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => o.LoginPath = "/account/login");
        builder.Services.AddAuthorization();
        builder.Services.AddAntiforgery();
        builder.Services.AddRateLimiter(_ => { });
        builder.Services.AddSingleton(publicWalls);
        builder.Services.AddSingleton(kiosk);
        var app = builder.Build();
        app.ConfigureAuthenticationMiddlewares(b => b.UseMiddleware<PublicGymRedirect>());
        app.MapGet("/gyms/{**rest}", () => "the signed-in page").RequireAuthorization();
        app.MapGet("/in", (HttpContext http) => http.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "Climber__gh|1")], CookieAuthenticationDefaults.AuthenticationScheme))));
        await app.StartAsync();
        return app;
    }
}
