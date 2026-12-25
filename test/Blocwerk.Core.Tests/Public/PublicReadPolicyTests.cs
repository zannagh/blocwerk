// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The <c>PublicRead</c> policy (threat review 4.1) on the registered routes, evaluated as the app evaluates it: it admits a
/// caller with nothing only while the instance switch is on, a browser user and a linked device key always, and never a
/// wall, personal or other key. With the switch off it is the sync policy. It sits on the read routes a visitor uses
/// (the eight wall reads, a new visit, the visit's avatars, comments and videos, and what a wall and a boulder show a visitor) and on nothing else.
/// </summary>
public sealed class PublicReadPolicyTests
{
    private static readonly string[] PublicReadRoutes =
    [
        AssetEndpoints.Route, AssetEndpoints.VariantRoute, DocumentEndpoints.Route, DocumentEndpoints.IndexRoute,
        FeedEndpoints.WallChangesRoute, FeedEndpoints.StreamRoute, ShareWallReadEndpoints.View3DRoute, ShareWallReadEndpoints.LeaderboardRoute,
        VisitorAvatarEndpoints.Route, VisitorContentEndpoints.CommentsRoute, VisitorContentEndpoints.VideosRoute,
        PublicVisitEndpoint.Route, ScanViewEndpoint.Route, VisitorWallEndpoint.Route, VisitorWallEndpoint.BoulderRoute,
    ];

    [Fact]
    public void ThePolicy_IsOnTheVisitorsReadRoutes_AndOnNoWrite()
    {
        var guarded = Guarded();

        Assert.Equal(PublicReadRoutes.Order().ToArray(), guarded.Select(e => e.RoutePattern.RawText!).Distinct().Order().ToArray());
        Assert.All(guarded, e => Assert.All(
            e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods,
            m => Assert.True(HttpMethods.IsGet(m) || HttpMethods.IsHead(m), $"{m} {e.RoutePattern.RawText}")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACallerWithNothing_IsAdmitted_OnlyWhileTheSwitchIsOn(bool switchedOn)
    {
        await using var services = Services(switchedOn ? PublicWallsSwitch.On : PublicWallsSwitch.Off);

        foreach (var endpoint in Guarded())
        {
            Assert.Equal(switchedOn, await AdmitsAsync(services, endpoint, new ClaimsPrincipal(new ClaimsIdentity()), token: null));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABrowserUser_ADeviceKey_AndAShareToken_AreAdmitted_WhateverTheSwitch(bool switchedOn)
    {
        await using var services = Services(switchedOn ? PublicWallsSwitch.On : PublicWallsSwitch.Off);

        foreach (var endpoint in Guarded())
        {
            Assert.True(await AdmitsAsync(services, endpoint, FeedRouteFixture.SignedIn(), token: null));
            Assert.True(await AdmitsAsync(services, endpoint, DeviceKeyTestPrincipals.Device(), token: null));
            Assert.True(await AdmitsAsync(services, endpoint, new ClaimsPrincipal(new ClaimsIdentity()), token: "any"));
        }
    }

    [Fact]
    public async Task AWallKey_APersonalKey_AndABareKey_AreNeverAdmitted_EvenWithTheSwitchOn()
    {
        await using var services = Services(PublicWallsSwitch.On);

        foreach (var endpoint in Guarded())
        {
            Assert.False(await AdmitsAsync(services, endpoint, DeviceKeyTestPrincipals.Wall(), token: "any"));
            Assert.False(await AdmitsAsync(services, endpoint, DeviceKeyTestPrincipals.Plain(), token: "any"));
            Assert.False(await AdmitsAsync(services, endpoint, FeedRouteFixture.ApiKey(), token: null));
        }
    }

    private static List<RouteEndpoint> Guarded() =>
        ApiSurfaceAuthorizationTests.AllEndpoints()
            .Where(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(d => d.Policy == BlocwerkPolicies.PublicRead))
            .ToList();

    private static async Task<bool> AdmitsAsync(IServiceProvider services, RouteEndpoint endpoint, ClaimsPrincipal user, string? token)
    {
        var policy = await AuthorizationPolicy.CombineAsync(
            services.GetRequiredService<IAuthorizationPolicyProvider>(),
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
        var http = new DefaultHttpContext { RequestServices = services, User = user };
        if (token is not null)
        {
            http.Request.QueryString = new QueryString("?token=" + token);
        }

        http.SetEndpoint(endpoint);
        return (await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, http, policy!)).Succeeded;
    }

    private static ServiceProvider Services(PublicWallsSwitch publicWalls)
    {
        var services = new ServiceCollection().AddLogging().AddAuthorization(AuthenticationServices.AddBlocwerkPolicies);
        services.AddSingleton(publicWalls);
        services.AddSingleton<IAuthorizationHandler, WallGalleryImageHandler>();
        services.AddSingleton(Substitute.For<IKioskContext>());
        services.AddSingleton(Substitute.For<IHttpContextAccessor>());
        return services.BuildServiceProvider();
    }
}
