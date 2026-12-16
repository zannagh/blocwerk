// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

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

    [Fact]
    public async Task ARefusedAdmin_Is403()
    {
        var result = await DemoAdminEndpoints.RunAsync<int>(() => throw new UnauthorizedAccessException());

        Assert.IsType<ForbidHttpResult>(result);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    public async Task ARefusedRequest_Is400_WithTheServicesWords(Type error)
    {
        var result = await DemoAdminEndpoints.RunAsync<int>(
            () => throw (Exception)Activator.CreateInstance(error, "Not like this.")!);

        var bad = Assert.IsType<BadRequest<ApiErrorResponse>>(result);
        Assert.Equal("Not like this.", bad.Value!.Message);
    }

    [Fact]
    public async Task ADoneRequest_Is200_WithItsResult()
    {
        var result = await DemoAdminEndpoints.RunAsync(() => Task.FromResult(7));

        Assert.Equal(7, Assert.IsType<Ok<int>>(result).Value);
    }
}
