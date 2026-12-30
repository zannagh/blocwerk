// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Blocwerk.Authentication.Kiosk;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Visits;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/visit/{token}</c> for the companion app: a guest reads what the link is and starts the visit (getting the
/// browser's visit cookie); the same claim again gets the same visit, another device is told it was used; a signed-in
/// member is sent to the wall and anybody else signed in told the link is for guests, neither using it; and the Apple app
/// site association file that sends these links to the app.
/// </summary>
public sealed class VisitApiControllerTests
{
    [Fact]
    public async Task AGuest_ReadsTheLink_ThenStartsTheVisit_AndGetsTheVisitCookie()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (visits, created) = await LinkAsync(h);
        VisitFixture.GoAnonymous(h);

        var read = Body(await Controller(visits, out _).Get(created.Token, default));
        Assert.Equal(("Open", (Guid?)null, "Test Wall"), (read.State, read.WallId, read.WallName)); // named, like the page; no id
        Assert.Equal(new VisitAntiforgery("X-Blocwerk-Antiforgery", "request-token"), read.Antiforgery);

        var claim = Guid.NewGuid();
        var started = Body(await Controller(visits, out var http).Start(created.Token, new VisitStartRequest { Claim = claim }, default));
        Assert.Equal(("GoToWall", h.WallId), (started.State, started.WallId));
        Assert.Contains(VisitGrantCookie.Name + "=", http.Response.Headers.SetCookie.ToString());

        // A retry with the same claim (no cookie stored yet) gets the same visit; another device is told it was used.
        Assert.Equal("GoToWall", Body(await Controller(visits, out _).Start(created.Token, new VisitStartRequest { Claim = claim }, default)).State);
        var other = await Controller(visits, out _).Start(created.Token, new VisitStartRequest { Claim = Guid.NewGuid() }, default);
        Assert.Equal(new VisitLinkResponse("Used", null, null, null), Conflict(other));
    }

    [Fact]
    public async Task ADeviceAlreadyVisiting_ReadsGoToWall()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (visits, created) = await LinkAsync(h);
        VisitFixture.GoAnonymous(h);
        await Controller(visits, out var first).Start(created.Token, new VisitStartRequest { Claim = Guid.NewGuid() }, default);
        var cookie = first.Response.Headers.SetCookie.ToString().Split(';')[0];

        var again = Controller(visits, out var http);
        http.Request.Headers.Cookie = cookie;
        Assert.Equal("GoToWall", Body(await again.Get(created.Token, default)).State);
    }

    [Theory]
    [InlineData(WallRole.Member, "GoToWall")]
    [InlineData(WallRole.Guest, "GoToWall")]
    [InlineData(null, "SignedIn")]
    public async Task ASignedInCaller_NeverUsesTheLink(WallRole? role, string state)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (visits, created) = await LinkAsync(h);
        h.ActingUser = role is { } r ? await h.AddMemberAsync("someone@test", r) : await OutsiderAsync(h);

        Assert.Equal(state, Body(await Controller(visits, out _, DeviceKeyTestPrincipals.Device()).Get(created.Token, default)).State);
        Assert.Equal(state, Conflict(await Controller(visits, out _, DeviceKeyTestPrincipals.Device())
            .Start(created.Token, new VisitStartRequest { Claim = Guid.NewGuid() }, default)).State);
        Assert.Equal(VisitLinkStatus.Open, (await visits.LookUpAsync(created.Token)).Status);
    }

    [Fact]
    public async Task AnUnknownOrExpiredLink_TellsSo_AndTheWallStaysHidden()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var clock = new VisitTestClock(DateTimeOffset.UtcNow);
        var visits = VisitFixture.Service(h, clock);
        var created = await visits.CreateAsync(h.WallId);
        VisitFixture.GoAnonymous(h);

        Assert.Equal(new VisitLinkResponse("Invalid", null, null, null), Body(await Controller(visits, out _).Get("not-a-token", default)));
        clock.Advance(WallVisitService.Lifetime + TimeSpan.FromMinutes(1));
        Assert.Equal(new VisitLinkResponse("Expired", null, null, null), Body(await Controller(visits, out _).Get(created.Token, default)));
        Assert.Equal("Expired", Conflict(await Controller(visits, out _).Start(created.Token, new VisitStartRequest { Claim = Guid.NewGuid() }, default)).State);
    }

    [Fact]
    public async Task StartingNeedsAClaim_AndIsRefusedToAKioskTablet()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (visits, created) = await LinkAsync(h);
        VisitFixture.GoAnonymous(h);

        Assert.IsType<BadRequestObjectResult>((await Controller(visits, out _).Start(created.Token, new VisitStartRequest(), default)).Result);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var refused = await new VisitApiController(visits, Cookie(), kiosk, Antiforgery()) { ControllerContext = Context(new ClaimsPrincipal(), out _) }
            .Start(created.Token, new VisitStartRequest { Claim = Guid.NewGuid() }, default);
        Assert.Equal(403, Assert.IsType<StatusCodeResult>(refused.Result).StatusCode);
        Assert.Equal(VisitLinkStatus.Open, (await visits.LookUpAsync(created.Token)).Status);
    }

    [Fact]
    public void TheRoutes_DeclareAuthorization_AndAdmitEverybody()
    {
        var type = typeof(VisitApiController);
        Assert.NotNull(type.GetCustomAttribute<AuthorizeAttribute>());
        Assert.NotNull(type.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(type.GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>());
    }

    [Fact]
    public async Task AGuestStartWithoutTheAntiforgeryToken_Is400_AndTheLinkStaysUnused()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (visits, created) = await LinkAsync(h);
        VisitFixture.GoAnonymous(h);
        var antiforgery = Substitute.For<IAntiforgery>();
        antiforgery.IsRequestValidAsync(Arg.Any<HttpContext>()).Returns(false);
        var kiosk = Substitute.For<IKioskContext>();
        var api = new VisitApiController(visits, SharedCookie, kiosk, antiforgery) { ControllerContext = Context(new ClaimsPrincipal(), out _) };

        var refused = Assert.IsType<BadRequestObjectResult>((await api.Start(created.Token, new VisitStartRequest { Claim = Guid.NewGuid() }, default)).Result);
        Assert.Equal(VisitApiController.MissingAntiforgery, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
        Assert.Equal(VisitLinkStatus.Open, (await visits.LookUpAsync(created.Token)).Status);
    }

    [Fact]
    public void TheAppSiteAssociation_SendsJoinVisitAndWallLinks_ToTheApp()
    {
        var result = Assert.IsType<JsonResult>(new AppleAppSiteAssociationController { ControllerContext = Context(new ClaimsPrincipal(), out var http) }.Get());
        var json = JsonSerializer.Serialize(result.Value);

        const string id = "????????-????-????-????-????????????";
        string[] paths = ["/join/*", "/visit/*", "/walls/*", $"/gyms/{id}", $"/gyms/{id}/plan", $"/gyms/{id}/sections/{id}", $"/gyms/{id}/boulders/{id}"];
        var components = string.Join(',', paths.Select(path => $$"""{"/":"{{path}}"}"""));
        Assert.Equal(
            $$$"""{"applinks":{"details":[{"appIDs":["5MAFJY995R.me.zannagh.blocwerk.ios"],"components":[{{{components}}}]}]}}""",
            json);
        Assert.Equal("public, max-age=3600", http.Response.Headers.CacheControl.ToString());
        Assert.NotNull(typeof(AppleAppSiteAssociationController).GetCustomAttribute<AllowAnonymousAttribute>());
    }

    private static VisitLinkResponse Body(ActionResult<VisitLinkResponse> result) =>
        Assert.IsType<VisitLinkResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private static VisitLinkResponse Conflict(ActionResult<VisitLinkResponse> result) =>
        Assert.IsType<VisitLinkResponse>(Assert.IsType<ConflictObjectResult>(result.Result).Value);

    private static async Task<(WallVisitService Visits, VisitLinkCreated Created)> LinkAsync(WallTestHarness h)
    {
        var visits = VisitFixture.Service(h, new VisitTestClock(DateTimeOffset.UtcNow));
        return (visits, await visits.CreateAsync(h.WallId));
    }

    private static async Task<Entities.User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new Entities.User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static readonly VisitGrantCookie SharedCookie = Cookie();

    private static VisitGrantCookie Cookie() => new(new EphemeralDataProtectionProvider());

    private static VisitApiController Controller(IWallVisitService visits, out HttpContext http, ClaimsPrincipal? user = null)
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(false);
        return new VisitApiController(visits, SharedCookie, kiosk, Antiforgery()) { ControllerContext = Context(user ?? new ClaimsPrincipal(), out http) };
    }

    private static IAntiforgery Antiforgery()
    {
        var antiforgery = Substitute.For<IAntiforgery>();
        antiforgery.GetAndStoreTokens(Arg.Any<HttpContext>()).Returns(new AntiforgeryTokenSet("request-token", "cookie-token", "form", "X-Blocwerk-Antiforgery"));
        antiforgery.IsRequestValidAsync(Arg.Any<HttpContext>()).Returns(true);
        return antiforgery;
    }

    private static ControllerContext Context(ClaimsPrincipal user, out HttpContext http)
    {
        http = new DefaultHttpContext { User = user };
        http.Request.Scheme = "https";
        return new ControllerContext { HttpContext = (DefaultHttpContext)http };
    }
}
