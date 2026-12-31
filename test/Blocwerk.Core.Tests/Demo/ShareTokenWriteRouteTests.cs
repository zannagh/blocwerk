// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Guests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The demo wall's share token is public on purpose, so it must open no write. Walks every write route of the web and
/// the device API with the token in the query and no credential, through the app's own policies and all three of its
/// authorization handlers: each must be refused before its handler runs (a 401 or 403). A route anybody may call
/// without a credential must be listed here with the reason the token gives it nothing.
/// </summary>
public sealed class ShareTokenWriteRouteTests
{
    private const string Token = "demo-share-token";

    /// <summary>Write routes that admit a caller with no credential at all, and why the share token changes nothing there.</summary>
    private static readonly Dictionary<string, string> OpenToAnybody = new(StringComparer.Ordinal)
    {
        ["POST api/device-link/apple"] = "Sign in with Apple: the Apple identity token in the body is the credential; no wall",
        ["POST api/device-link/apple/nonce"] = "hands out a sign-in nonce; writes to no wall",
        ["POST api/device-link/password"] = "password sign-in: the username and password in the body are the credential; no wall",
        ["POST api/device-link/token"] = "redeems a device-link code a signed-in person approved; the code is the credential",
        ["POST api/wall-training/projects"] = "a visitor's own Wall Training photo, with its own limits; belongs to no wall, and the token adds nothing",
        ["POST api/v1/visit/{token}/start"] = "redeems a visitor link (its own token, not a share token); none is made for the demo",
        ["POST visit/{token}/start"] = "the browser's form of the same visitor-link redemption",
        ["POST kiosk/act-as"] = "picks a member on a registered tablet: needs the kiosk device cookie and the member's PIN",
        ["POST kiosk/pair/complete"] = "claims a pairing a wall admin approved, with its claim ticket; the demo is never paired",
        ["POST kiosk/register"] = "registers a tablet with a kiosk key; no kiosk key is made for the demo",
        ["POST kiosk/release"] = "signs the picked member out of the tablet; only removes privilege",
        ["POST kiosk/unregister"] = "removes the tablet's own registration; only removes privilege",
    };

    [Fact]
    public Task EveryWriteRoute_RefusesTheShareToken_WithoutACredential() => WalkAsync(Token, PublicWallsSwitch.Off);

    /// <summary>
    /// The "no token, public wall" case: with the instance switch on a caller with nothing at all is admitted to the public
    /// read routes, and that must open no write either. The same list of routes open to anybody holds.
    /// </summary>
    [Fact]
    public Task EveryWriteRoute_RefusesACallerWithNothing_WithPublicWallsOn() => WalkAsync(null, PublicWallsSwitch.On);

    /// <summary>And with both: a share token on an instance that runs public walls.</summary>
    [Fact]
    public Task EveryWriteRoute_RefusesTheShareToken_WithPublicWallsOn() => WalkAsync(Token, PublicWallsSwitch.On);

    /// <summary>The control for the public case: the same evaluation admits a caller with nothing on the document index.</summary>
    [Fact]
    public async Task TheSameEvaluation_AdmitsACallerWithNothing_OnTheDocumentIndex_OnlyWithPublicWallsOn()
    {
        var endpoint = Assert.Single(ApiSurfaceAuthorizationTests.AllEndpoints().Where(e => e.RoutePattern.RawText == Web.Endpoints.DocumentEndpoints.IndexRoute));
        foreach (var (publicWalls, admitted) in new[] { (PublicWallsSwitch.On, true), (PublicWallsSwitch.Off, false) })
        {
            await using var services = Services(publicWalls);
            var policy = await AuthorizationPolicy.CombineAsync(
                services.GetRequiredService<IAuthorizationPolicyProvider>(),
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
            var http = Request(services, endpoint, null);

            Assert.Equal(admitted, (await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(http.User, http, policy!)).Succeeded);
        }
    }

    private static async Task WalkAsync(string? token, PublicWallsSwitch publicWalls)
    {
        await using var services = Services(publicWalls);
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var provider = services.GetRequiredService<IAuthorizationPolicyProvider>();
        var admitted = new List<string>();
        var open = new List<string>();
        var routes = WriteRouteTable.All();

        foreach (var (method, endpoint) in routes)
        {
            var key = $"{method} {endpoint.RoutePattern.RawText!.TrimStart('/')}";
            var data = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
            var policies = endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>();
            if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null || (data.Count == 0 && policies.Count == 0))
            {
                open.Add(key);
                continue;
            }

            var policy = await AuthorizationPolicy.CombineAsync(provider, data, policies);
            var http = Request(services, endpoint, token);
            if ((await authorization.AuthorizeAsync(http.User, http, policy!)).Succeeded)
            {
                admitted.Add(key);
            }
        }

        Assert.True(routes.Count > 150, $"Only {routes.Count} write routes found: the route table lost its registrations.");
        Assert.True(admitted.Count == 0, "These writes open without a credential:" + Environment.NewLine + string.Join(Environment.NewLine, admitted));
        var unlisted = open.Except(OpenToAnybody.Keys).Order(StringComparer.Ordinal).ToList();
        var stale = OpenToAnybody.Keys.Except(open).Order(StringComparer.Ordinal).ToList();
        Assert.True(
            unlisted.Count == 0 && stale.Count == 0,
            "A write route without a credential must be listed with the reason the share token (or a public wall) gives it nothing." + Environment.NewLine
            + "Not listed: " + string.Join(", ", unlisted) + Environment.NewLine + "Listed but gone: " + string.Join(", ", stale));
    }

    /// <summary>The control: the same evaluation admits the token on the document index, a read it is made for.</summary>
    [Fact]
    public async Task TheSameEvaluation_AdmitsTheShareToken_OnTheDocumentIndex()
    {
        await using var services = Services();
        var endpoint = Assert.Single(ApiSurfaceAuthorizationTests.AllEndpoints().Where(e => e.RoutePattern.RawText == Web.Endpoints.DocumentEndpoints.IndexRoute));
        var policy = await AuthorizationPolicy.CombineAsync(
            services.GetRequiredService<IAuthorizationPolicyProvider>(),
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
        var http = Request(services, endpoint, Token);

        Assert.True((await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(http.User, http, policy!)).Succeeded);
    }

    private static DefaultHttpContext Request(IServiceProvider services, RouteEndpoint endpoint, string? token)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity()),
        };
        if (token is not null)
        {
            http.Request.QueryString = new QueryString("?token=" + token);
        }

        http.SetEndpoint(endpoint);
        foreach (var parameter in endpoint.RoutePattern.Parameters)
        {
            http.Request.RouteValues[parameter.Name] = Guid.NewGuid().ToString();
        }

        return http;
    }

    private static ServiceProvider Services(PublicWallsSwitch? publicWalls = null)
    {
        var services = new ServiceCollection().AddLogging().AddAuthorization(AuthenticationServices.AddBlocwerkPolicies);
        services.AddSingleton(publicWalls ?? PublicWallsSwitch.Off);
        services.AddSingleton<IAuthorizationHandler, WallGalleryImageHandler>();
        services.AddSingleton<IAuthorizationHandler, KioskRouteHandler>();
        services.AddSingleton<IAuthorizationHandler, AppAdminHandler>();
        services.AddSingleton(Substitute.For<IKioskContext>());
        services.AddSingleton(Substitute.For<IHttpContextAccessor>());
        var users = Substitute.For<ICurrentUserService>();
        users.GetCurrentUserAsync().Returns<Task<User>>(_ => throw new UnauthorizedAccessException());
        services.AddSingleton(users);
        return services.BuildServiceProvider();
    }
}
