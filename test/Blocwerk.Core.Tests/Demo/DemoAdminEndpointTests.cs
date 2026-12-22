// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The app admin's demo routes: each asks for the app-admin policy and turns an API-key principal away, and a refusal of
/// the service becomes a 403 or a 400 with its words (the service itself checks the admin again, see
/// <see cref="DemoAdminServiceTests"/>).
/// </summary>
public sealed class DemoAdminEndpointTests
{
    public static TheoryData<string, string> Routes => new()
    {
        { "POST", DemoAdminEndpoints.CreateRoute },
        { "POST", DemoAdminEndpoints.RefreshRoute },
        { "GET", DemoAdminEndpoints.LookOverRoute },
        { "PUT", DemoAdminEndpoints.LookOverRoute },
        { "GET", DemoAdminEndpoints.PhotoRoute },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public void EveryDemoRoute_NeedsAnAppAdmin_AndRefusesApiKeys(string method, string route)
    {
        var endpoint = Assert.Single(
            ApiSurfaceAuthorizationTests.AllEndpoints(),
            e => e.RoutePattern.RawText == route
                 && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));

        Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), a => a.Policy == BlocwerkPolicies.AppAdmin);
        Assert.NotNull(endpoint.Metadata.GetMetadata<DeniesApiKeyPrincipals>());
    }

    /// <summary>The routes' own policies, as the app evaluates them, for a signed-in caller of each kind.</summary>
    [Theory]
    [MemberData(nameof(Routes))]
    public async Task ANonAdmin_AndAnAppAdminsApiKey_AreRefused_AnAppAdminIsLetIn(string method, string route)
    {
        var endpoint = Assert.Single(
            ApiSurfaceAuthorizationTests.AllEndpoints(),
            e => e.RoutePattern.RawText == route
                 && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));

        Assert.False(await AdmitsAsync(endpoint, IdentityRole.User, "Cookies"));
        Assert.False(await AdmitsAsync(endpoint, IdentityRole.Admin, ApiKeyAuthenticationHandler.SchemeName));
        Assert.True(await AdmitsAsync(endpoint, IdentityRole.Admin, "Cookies"));
    }

    [Fact]
    public async Task ARefusedAdmin_Is403()
    {
        var result = await DemoAdminEndpoints.RunAsync<int>(() => throw new UnauthorizedAccessException());

        Assert.IsType<ForbidHttpResult>(result);
    }

    [Fact]
    public async Task ARefusedRequest_Is400_WithTheServicesWords()
    {
        var result = await DemoAdminEndpoints.RunAsync<int>(() => throw new UserFacingException("Not like this."));

        var bad = Assert.IsType<BadRequest<ApiErrorResponse>>(result);
        Assert.Equal("Not like this.", bad.Value!.Message);
    }

    [Fact]
    public async Task AnyOtherError_IsNotAnsweredWithItsText() =>
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => DemoAdminEndpoints.RunAsync<int>(() => throw new InvalidOperationException("relation \"Walls\"")));

    [Fact]
    public async Task ADoneRequest_Is200_WithItsResult()
    {
        var result = await DemoAdminEndpoints.RunAsync(() => Task.FromResult(7));

        Assert.Equal(7, Assert.IsType<Ok<int>>(result).Value);
    }

    private static async Task<bool> AdmitsAsync(RouteEndpoint endpoint, IdentityRole role, string scheme)
    {
        var users = Substitute.For<ICurrentUserService>();
        users.GetCurrentUserAsync().Returns(new User { Identifier = "someone", DisplayName = "Someone", Role = role });
        await using var services = new ServiceCollection().AddLogging()
            .AddAuthorization(AuthenticationServices.AddBlocwerkPolicies)
            .AddSingleton<IAuthorizationHandler, AppAdminHandler>()
            .AddSingleton(users)
            .BuildServiceProvider();
        var policy = await AuthorizationPolicy.CombineAsync(
            services.GetRequiredService<IAuthorizationPolicyProvider>(),
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "someone")], scheme));
        var http = new DefaultHttpContext { RequestServices = services, User = user };
        http.SetEndpoint(endpoint);
        return (await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, http, policy!)).Succeeded;
    }
}
